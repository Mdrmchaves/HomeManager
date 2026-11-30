using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests;

/// <summary>
/// Household lifecycle: create, join, read, settings and delete. Status codes follow the current controller:
/// business failures come back as 200 (or 201/204 on success) with <c>success = false</c>, except validation (400).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class HouseholdTests(ApiFactory api)
{
    public sealed record Envelope<T>(bool Success, string Message, T? Data);
    public sealed record HouseholdDto(Guid Id, string Name, string DefaultCurrency, string InviteCode);

    private static async Task<Envelope<HouseholdDto>> ReadHouseholdAsync(HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<Envelope<HouseholdDto>>())!;

    private Task<string> InviteCodeOf(Guid householdId) =>
        api.QueryAsync(db => db.Households.Where(h => h.Id == householdId).Select(h => h.InviteCode).SingleAsync());

    private Task<string> NameOf(Guid householdId) =>
        api.QueryAsync(db => db.Households.Where(h => h.Id == householdId).Select(h => h.Name).SingleAsync());

    private Task<string> CurrencyOf(Guid householdId) =>
        api.QueryAsync(db => db.Households.Where(h => h.Id == householdId).Select(h => h.DefaultCurrency).SingleAsync());

    private Task<int> MembershipCount(Guid householdId, Guid userId) =>
        api.QueryAsync(db => db.HouseholdUsers.CountAsync(hu => hu.HouseholdId == householdId && hu.UserId == userId));

    private Task<int> HouseholdCount(Guid householdId) =>
        api.QueryAsync(db => db.Households.CountAsync(h => h.Id == householdId));

    [Fact]
    public async Task Create_household_makes_caller_the_owner_member()
    {
        await api.ResetAsync();
        var user = await Seed.CreateUserAsync(api, "Criador");

        var res = await api.ClientFor(user).PostAsJsonAsync("/api/household", new { name = "Casa Nova", defaultCurrency = "eur" });

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await ReadHouseholdAsync(res);
        Assert.True(body.Success);
        Assert.Equal("Casa Nova", body.Data!.Name);
        Assert.Equal("EUR", body.Data.DefaultCurrency);
        var role = await api.QueryAsync(db => db.HouseholdUsers
            .Where(hu => hu.HouseholdId == body.Data.Id && hu.UserId == user.Id)
            .Select(hu => hu.Role).SingleAsync());
        Assert.Equal("owner", role);
    }

    [Fact]
    public async Task Create_household_without_currency_defaults_to_brl()
    {
        await api.ResetAsync();
        var user = await Seed.CreateUserAsync(api);

        var res = await api.ClientFor(user).PostAsJsonAsync("/api/household", new { name = "Casa Padrao" });

        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.Equal("BRL", (await ReadHouseholdAsync(res)).Data!.DefaultCurrency);
    }

    [Fact]
    public async Task Create_household_with_one_character_name_returns_400_and_creates_nothing()
    {
        await api.ResetAsync();
        var user = await Seed.CreateUserAsync(api);

        var res = await api.ClientFor(user).PostAsJsonAsync("/api/household", new { name = "A" });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(0, await api.QueryAsync(db => db.HouseholdUsers.CountAsync(hu => hu.UserId == user.Id)));
    }

    [Fact]
    public async Task Join_with_invite_code_adds_second_member_who_sees_data_and_can_be_assigned_a_task()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var owner = api.ClientFor(h.User);
        var joiner = await Seed.CreateUserAsync(api, "Convidado");
        var joinerClient = api.ClientFor(joiner);

        var invite = await InviteCodeOf(h.Id);
        var join = await joinerClient.PostAsync($"/api/household/join/{invite}", null);

        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        var joinBody = await ReadHouseholdAsync(join);
        Assert.True(joinBody.Success);
        Assert.Equal(h.Id, joinBody.Data!.Id);
        Assert.Equal("member", await api.QueryAsync(db => db.HouseholdUsers
            .Where(hu => hu.HouseholdId == h.Id && hu.UserId == joiner.Id).Select(hu => hu.Role).SingleAsync()));

        // The new member reads the household and the household's inventory.
        var get = await ReadHouseholdAsync(await joinerClient.GetAsync($"/api/household/{h.Id}"));
        Assert.True(get.Success);
        Assert.Equal(h.Id, get.Data!.Id);

        var created = await owner.PostAsJsonAsync("/api/inventory/items", new { householdId = h.Id, name = "Furadeira" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var items = await joinerClient.GetFromJsonAsync<Envelope<PageDto<InventoryItemDto>>>(
            $"/api/inventory/items?householdId={h.Id}");
        Assert.Equal(1, items!.Data!.Total);
        Assert.Equal("Furadeira", items.Data.Items[0].Name);

        // The new member can be assigned a task of the household.
        var task = await owner.PostAsJsonAsync("/api/tasks", new { householdId = h.Id, title = "Limpar filtro", assigneeId = joiner.Id });
        Assert.Equal(HttpStatusCode.Created, task.StatusCode);
        Assert.Equal(joiner.Id, await api.QueryAsync(db => db.Tasks
            .Where(t => t.HouseholdId == h.Id && t.Title == "Limpar filtro").Select(t => t.AssigneeId).SingleAsync()));
    }

    [Fact]
    public async Task Join_with_unknown_invite_code_returns_error_envelope_and_creates_no_membership()
    {
        await api.ResetAsync();
        var outsider = await Seed.CreateUserAsync(api);

        var res = await api.ClientFor(outsider).PostAsync("/api/household/join/NAOEXISTE", null);

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await ReadHouseholdAsync(res);
        Assert.False(body.Success);
        Assert.Equal("Invalid invite code", body.Message);
        Assert.Equal(0, await api.QueryAsync(db => db.HouseholdUsers.CountAsync(hu => hu.UserId == outsider.Id)));
    }

    [Fact]
    public async Task Join_twice_is_refused_and_keeps_a_single_membership()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var invite = await InviteCodeOf(h.Id);

        var res = await api.ClientFor(h.User).PostAsync($"/api/household/join/{invite}", null);

        var body = await ReadHouseholdAsync(res);
        Assert.False(body.Success);
        Assert.Equal("You are already a member of this household", body.Message);
        Assert.Equal(1, await MembershipCount(h.Id, h.User.Id));
    }

    [Fact]
    public async Task Get_household_as_non_member_returns_not_found_envelope()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var outsider = await Seed.CreateUserAsync(api);

        var res = await api.ClientFor(outsider).GetAsync($"/api/household/{h.Id}");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await ReadHouseholdAsync(res);
        Assert.False(body.Success);
        Assert.Equal("Household not found", body.Message);
    }

    [Fact]
    public async Task Get_my_households_lists_only_households_the_user_belongs_to()
    {
        await api.ResetAsync();
        var mine = await Seed.CreateHouseholdAsync(api);
        var other = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(mine.User).GetFromJsonAsync<Envelope<List<HouseholdDto>>>("/api/household");

        Assert.True(res!.Success);
        Assert.Contains(res.Data!, h => h.Id == mine.Id);
        Assert.DoesNotContain(res.Data!, h => h.Id == other.Id);
    }

    [Fact]
    public async Task Get_my_households_for_user_without_households_returns_empty_list()
    {
        await api.ResetAsync();
        var user = await Seed.CreateUserAsync(api);

        var res = await api.ClientFor(user).GetFromJsonAsync<Envelope<List<HouseholdDto>>>("/api/household");

        Assert.True(res!.Success);
        Assert.Empty(res.Data!);
    }

    [Theory]
    [InlineData("usd", "USD")]
    [InlineData("Eur", "EUR")]
    public async Task Settings_stores_currency_in_uppercase(string input, string expected)
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PatchAsJsonAsync($"/api/household/{h.Id}/settings",
            new { name = (string?)null, defaultCurrency = input });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(expected, (await ReadHouseholdAsync(res)).Data!.DefaultCurrency);
        Assert.Equal(expected, await CurrencyOf(h.Id));
    }

    [Fact]
    public async Task Settings_trims_name_and_changes_it()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PatchAsJsonAsync($"/api/household/{h.Id}/settings",
            new { name = "  Casa Renomeada  ", defaultCurrency = (string?)null });

        var body = await ReadHouseholdAsync(res);
        Assert.True(body.Success);
        Assert.Equal("Casa Renomeada", body.Data!.Name);
        Assert.Equal("Casa Renomeada", await NameOf(h.Id));
        Assert.Equal(h.Currency, await CurrencyOf(h.Id));
    }

    [Fact]
    public async Task Settings_with_blank_fields_keeps_current_name_and_currency()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var nameBefore = await NameOf(h.Id);

        var res = await api.ClientFor(h.User).PatchAsJsonAsync($"/api/household/{h.Id}/settings",
            new { name = "   ", defaultCurrency = "" });

        Assert.True((await ReadHouseholdAsync(res)).Success);
        Assert.Equal(nameBefore, await NameOf(h.Id));
        Assert.Equal(h.Currency, await CurrencyOf(h.Id));
    }

    [Fact]
    public async Task Settings_as_plain_member_is_allowed_today()
    {
        // BUG?: the settings endpoint only checks membership, not ownership, so any member can rename the household
        // and change its currency. Documented as the current behavior.
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var member = await Seed.CreateUserAsync(api);
        await Seed.AddMemberAsync(api, h.Id, member);

        var res = await api.ClientFor(member).PatchAsJsonAsync($"/api/household/{h.Id}/settings",
            new { name = "Renomeada pelo membro", defaultCurrency = "usd" });

        Assert.True((await ReadHouseholdAsync(res)).Success);
        Assert.Equal("Renomeada pelo membro", await NameOf(h.Id));
        Assert.Equal("USD", await CurrencyOf(h.Id));
    }

    [Fact]
    public async Task Settings_as_non_member_returns_access_denied_and_keeps_household()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var nameBefore = await NameOf(h.Id);
        var outsider = await Seed.CreateUserAsync(api);

        var res = await api.ClientFor(outsider).PatchAsJsonAsync($"/api/household/{h.Id}/settings",
            new { name = "Invasao", defaultCurrency = "usd" });

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await ReadHouseholdAsync(res);
        Assert.False(body.Success);
        Assert.Equal("Access denied", body.Message);
        Assert.Equal(nameBefore, await NameOf(h.Id));
        Assert.Equal(h.Currency, await CurrencyOf(h.Id));
    }

    [Fact]
    public async Task Delete_as_non_member_returns_access_denied_and_keeps_household()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var outsider = await Seed.CreateUserAsync(api);

        var res = await api.ClientFor(outsider).DeleteAsync($"/api/household/{h.Id}");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<Envelope<bool>>();
        Assert.False(body!.Success);
        Assert.Equal("Access denied", body.Message);
        Assert.Equal(1, await HouseholdCount(h.Id));
    }

    [Fact]
    public async Task Delete_as_member_who_is_not_owner_is_refused()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var member = await Seed.CreateUserAsync(api);
        await Seed.AddMemberAsync(api, h.Id, member);

        var res = await api.ClientFor(member).DeleteAsync($"/api/household/{h.Id}");

        var body = await res.Content.ReadFromJsonAsync<Envelope<bool>>();
        Assert.False(body!.Success);
        Assert.Equal(1, await HouseholdCount(h.Id));
        Assert.Equal(2, await api.QueryAsync(db => db.HouseholdUsers.CountAsync(hu => hu.HouseholdId == h.Id)));
    }

    [Fact]
    public async Task Delete_by_owner_cascades_to_household_data_and_keeps_users()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var owner = api.ClientFor(h.User);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/inventory/items",
            new { householdId = h.Id, name = "Cadeira", locationId = h.LocationId, categoryId = h.CategoryId, listId = h.ListId })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/tasks",
            new { householdId = h.Id, title = "Limpar", assigneeId = h.User.Id })).StatusCode);

        var res = await owner.DeleteAsync($"/api/household/{h.Id}");

        var body = await res.Content.ReadFromJsonAsync<Envelope<bool>>();
        Assert.True(body!.Success);
        Assert.Equal(0, await HouseholdCount(h.Id));
        Assert.Equal(0, await api.QueryAsync(db => db.HouseholdUsers.CountAsync(hu => hu.HouseholdId == h.Id)));
        Assert.Equal(0, await api.QueryAsync(db => db.InventoryItems.CountAsync(i => i.HouseholdId == h.Id)));
        Assert.Equal(0, await api.QueryAsync(db => db.Locations.CountAsync(l => l.HouseholdId == h.Id)));
        Assert.Equal(0, await api.QueryAsync(db => db.Categories.CountAsync(c => c.HouseholdId == h.Id)));
        Assert.Equal(0, await api.QueryAsync(db => db.ItemLists.CountAsync(l => l.HouseholdId == h.Id)));
        Assert.Equal(0, await api.QueryAsync(db => db.FinanceAccounts.CountAsync(a => a.HouseholdId == h.Id)));
        Assert.Equal(0, await api.QueryAsync(db => db.Tasks.CountAsync(t => t.HouseholdId == h.Id)));
        // Users are not part of the household: the owner's account survives.
        Assert.Equal(1, await api.QueryAsync(db => db.Users.CountAsync(u => u.Id == h.User.Id)));
    }
}
