using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Models.Inventory;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests;

/// <summary>Inventory flows on an isolated household: listing, pagination, search, counts, resolve/restore.</summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryFlowTests(ApiFactory api)
{
    private static async Task<InventoryItemDto> AddItemAsync(HttpClient client, Guid householdId, string name,
        Guid? locationId = null, Guid? categoryId = null, string? destination = null)
    {
        var res = await client.PostAsJsonAsync("/api/inventory/items", new
        {
            householdId, name, locationId, categoryId, destination,
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiEnvelope<InventoryItemDto>>())!.Data!;
    }

    private static async Task<ApiEnvelope<T>> GetAsync<T>(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<ApiEnvelope<T>>(url))!;

    private async Task<Guid> AddLocationAsync(Guid householdId, string name) =>
        await api.QueryAsync(async db =>
        {
            var location = new Location { Id = Guid.NewGuid(), HouseholdId = householdId, Name = name };
            db.Locations.Add(location);
            await db.SaveChangesAsync();
            return location.Id;
        });

    [Fact]
    public async Task Items_list_paginates_without_overlap_and_reports_has_more()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        for (var i = 1; i <= 5; i++)
            await AddItemAsync(client, h.Id, $"Item {i}");

        var names = new HashSet<string>();
        var pages = new List<(int Count, bool HasMore)>();
        for (var page = 1; page <= 3; page++)
        {
            var body = await GetAsync<PageDto<InventoryItemDto>>(client,
                $"/api/inventory/items?householdId={h.Id}&page={page}&pageSize=2");
            Assert.True(body.Success);
            Assert.Equal(5, body.Data!.Total);
            Assert.Equal(page, body.Data.Page);
            Assert.Equal(2, body.Data.PageSize);
            pages.Add((body.Data.Items.Count, body.Data.HasMore));
            foreach (var item in body.Data.Items)
                names.Add(item.Name);
        }

        Assert.Equal(new[] { (2, true), (2, true), (1, false) }, pages);
        Assert.Equal(5, names.Count);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(500, 50)]
    public async Task Items_list_clamps_page_size_between_1_and_50(int requested, int expected)
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var body = await GetAsync<PageDto<InventoryItemDto>>(api.ClientFor(h.User),
            $"/api/inventory/items?householdId={h.Id}&pageSize={requested}");

        Assert.Equal(expected, body.Data!.PageSize);
    }

    [Fact]
    public async Task Items_list_shows_only_active_items_and_filters_by_location_including_null()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var garage = await AddLocationAsync(h.Id, "Garagem");
        var resolved = await AddItemAsync(client, h.Id, "Ja resolvido", locationId: h.LocationId);
        await AddItemAsync(client, h.Id, "Na garagem", locationId: garage);
        await AddItemAsync(client, h.Id, "Sem local");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(
            $"/api/inventory/items/{resolved.Id}/resolve", new { destination = "donate" })).StatusCode);

        var all = await GetAsync<PageDto<InventoryItemDto>>(client, $"/api/inventory/items?householdId={h.Id}");
        Assert.Equal(2, all.Data!.Total);
        Assert.DoesNotContain(all.Data.Items, i => i.Name == "Ja resolvido");

        var byLocation = await GetAsync<PageDto<InventoryItemDto>>(client,
            $"/api/inventory/items?householdId={h.Id}&locationId={garage}");
        Assert.Equal(new[] { "Na garagem" }, byLocation.Data!.Items.Select(i => i.Name));

        var withoutLocation = await GetAsync<PageDto<InventoryItemDto>>(client,
            $"/api/inventory/items?householdId={h.Id}&locationId=null");
        Assert.Equal(new[] { "Sem local" }, withoutLocation.Data!.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Items_list_of_foreign_household_is_empty_not_forbidden()
    {
        // Current behavior: the list query filters by membership, so a non-member gets 200 with no items.
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var outsider = await Seed.CreateUserAsync(api);
        await AddItemAsync(api.ClientFor(h.User), h.Id, "Segredo");

        var body = await GetAsync<PageDto<InventoryItemDto>>(api.ClientFor(outsider),
            $"/api/inventory/items?householdId={h.Id}");

        Assert.True(body.Success);
        Assert.Equal(0, body.Data!.Total);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a")]
    public async Task Search_with_less_than_two_characters_returns_400(string query)
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).GetAsync(
            $"/api/inventory/items/search?householdId={h.Id}&q={Uri.EscapeDataString(query)}");

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.False((await res.Content.ReadFromJsonAsync<ApiEnvelope<PageDto<InventoryItemDto>>>())!.Success);
    }

    [Fact]
    public async Task Search_is_case_insensitive_substring_and_ignores_resolved_items()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        await AddItemAsync(client, h.Id, "Arroz Integral");
        await AddItemAsync(client, h.Id, "Feijao Preto");
        var old = await AddItemAsync(client, h.Id, "Arroz Velho");
        await client.PostAsJsonAsync($"/api/inventory/items/{old.Id}/resolve", new { destination = "discard" });

        var arroz = await GetAsync<PageDto<InventoryItemDto>>(client,
            $"/api/inventory/items/search?householdId={h.Id}&q=ARROZ");
        Assert.Equal(new[] { "Arroz Integral" }, arroz.Data!.Items.Select(i => i.Name));

        var eij = await GetAsync<PageDto<InventoryItemDto>>(client,
            $"/api/inventory/items/search?householdId={h.Id}&q=eij");
        Assert.Equal(new[] { "Feijao Preto" }, eij.Data!.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Search_pagination_reports_has_more_on_last_page()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        for (var i = 1; i <= 3; i++)
            await AddItemAsync(client, h.Id, $"Caneca {i}");

        var first = await GetAsync<PageDto<InventoryItemDto>>(client,
            $"/api/inventory/items/search?householdId={h.Id}&q=caneca&page=1&pageSize=2");
        var second = await GetAsync<PageDto<InventoryItemDto>>(client,
            $"/api/inventory/items/search?householdId={h.Id}&q=caneca&page=2&pageSize=2");

        Assert.Equal(3, first.Data!.Total);
        Assert.Equal(2, first.Data.Items.Count);
        Assert.True(first.Data.HasMore);
        Assert.Single(second.Data!.Items);
        Assert.False(second.Data.HasMore);
    }

    [Fact]
    public async Task Counts_by_location_match_active_items_ordered_by_count_with_null_last()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var garage = await AddLocationAsync(h.Id, "Garagem");
        for (var i = 0; i < 3; i++)
            await AddItemAsync(client, h.Id, $"Local1-{i}", locationId: h.LocationId);
        await AddItemAsync(client, h.Id, "Garagem-1", locationId: garage);
        var resolved = await AddItemAsync(client, h.Id, "Resolvido", locationId: h.LocationId);
        await client.PostAsJsonAsync($"/api/inventory/items/{resolved.Id}/resolve", new { destination = "sell" });
        await AddItemAsync(client, h.Id, "Sem local");

        var body = await GetAsync<List<LocationCountDto>>(client,
            $"/api/inventory/items/counts/by-location?householdId={h.Id}");

        var counts = body.Data!;
        Assert.Equal(3, counts.Count);
        Assert.Equal((h.LocationId, 3), (counts[0].LocationId, counts[0].Count));
        Assert.Equal((garage, 1, "Garagem"), (counts[1].LocationId, counts[1].Count, counts[1].LocationName));
        Assert.Equal((null, 1), (counts[2].LocationId, counts[2].Count));
    }

    [Fact]
    public async Task Counts_by_destination_put_known_destinations_first_and_null_last()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        // Create validation accepts only title-case destinations (Undecided, Keep, Sell, Donate, Trash).
        // Known (ordered) ones are Keep, Sell, Donate; Trash is unknown, so it sorts after them and before null.
        await AddItemAsync(client, h.Id, "k1", destination: "Keep");
        await AddItemAsync(client, h.Id, "k2", destination: "Keep");
        await AddItemAsync(client, h.Id, "s1", destination: "Sell");
        await AddItemAsync(client, h.Id, "d1", destination: "Donate");
        await AddItemAsync(client, h.Id, "t1", destination: "Trash");
        await AddItemAsync(client, h.Id, "n1");

        var body = await GetAsync<List<DestinationCountDto>>(client,
            $"/api/inventory/items/counts/by-destination?householdId={h.Id}");

        Assert.Equal(
            new (string?, int)[] { ("Keep", 2), ("Sell", 1), ("Donate", 1), ("Trash", 1), (null, 1) },
            body.Data!.Select(d => (d.Destination, d.Count)).ToArray());
    }

    [Fact]
    public async Task Counts_by_location_for_non_member_is_403()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var outsider = await Seed.CreateUserAsync(api);

        var res = await api.ClientFor(outsider).GetAsync(
            $"/api/inventory/items/counts/by-location?householdId={h.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Resolve_then_restore_toggles_status_and_resolved_at()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var item = await AddItemAsync(client, h.Id, "Liquidificador", locationId: h.LocationId);

        var resolve = await client.PostAsJsonAsync($"/api/inventory/items/{item.Id}/resolve", new { destination = "donate" });

        Assert.Equal(HttpStatusCode.OK, resolve.StatusCode);
        var resolved = (await resolve.Content.ReadFromJsonAsync<ApiEnvelope<InventoryItemDto>>())!.Data!;
        Assert.Equal("resolved", resolved.Status);
        Assert.Equal("donate", resolved.Destination);
        // ResolvedAt comes from DateTime.UtcNow inside InventoryService (not the TestClock), so only presence is pinned.
        Assert.NotNull(resolved.ResolvedAt);
        var dbResolved = await api.QueryAsync(db => db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == item.Id));
        Assert.Equal("resolved", dbResolved.Status);
        Assert.NotNull(dbResolved.ResolvedAt);
        Assert.Equal(0, (await GetAsync<PageDto<InventoryItemDto>>(client,
            $"/api/inventory/items?householdId={h.Id}")).Data!.Total);

        var restore = await client.PostAsync($"/api/inventory/items/{item.Id}/restore", null);

        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        var restored = (await restore.Content.ReadFromJsonAsync<ApiEnvelope<InventoryItemDto>>())!.Data!;
        Assert.Equal("active", restored.Status);
        Assert.Null(restored.ResolvedAt);
        dbResolved = await api.QueryAsync(db => db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == item.Id));
        Assert.Equal("active", dbResolved.Status);
        Assert.Null(dbResolved.ResolvedAt);
        Assert.Equal(1, (await GetAsync<PageDto<InventoryItemDto>>(client,
            $"/api/inventory/items?householdId={h.Id}")).Data!.Total);
    }

    [Fact]
    public async Task Resolve_unknown_item_returns_404()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(h.User).PostAsJsonAsync(
            $"/api/inventory/items/{Guid.NewGuid()}/resolve", new { destination = "keep" });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
