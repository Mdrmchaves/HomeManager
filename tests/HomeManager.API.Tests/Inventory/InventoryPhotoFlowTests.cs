using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests;

/// <summary>
/// PhotoPathAllowedAsync through the inventory endpoints: own household prefix, legacy "items/..." objects
/// (accepted only for their owner, looked up in storage.objects) and rejection of foreign paths.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryPhotoFlowTests(ApiFactory api)
{
    /// <summary>Inserts a legacy photo row owned by <paramref name="ownerId"/> and returns its object name.</summary>
    private Task<string> InsertLegacyPhotoAsync(Guid ownerId)
    {
        var name = $"items/legacy-{Guid.NewGuid():N}.jpg";
        return api.QueryAsync(async db =>
        {
            await db.Database.ExecuteSqlAsync(
                $"insert into storage.objects (bucket_id, name, owner) values ('item-photos', {name}, {ownerId})");
            return name;
        });
    }

    private Task<int> ItemCountNamed(string name) =>
        api.QueryAsync(db => db.InventoryItems.CountAsync(i => i.Name == name));

    [Fact]
    public async Task Photo_under_own_household_prefix_is_accepted_on_create_and_update()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var photo = $"{h.Id}/foto.jpg";

        var create = await client.PostAsJsonAsync("/api/inventory/items",
            new { householdId = h.Id, name = "Com foto", photoUrl = photo });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<ApiEnvelope<InventoryItemDto>>())!.Data!.Id;

        var update = await client.PutAsJsonAsync($"/api/inventory/items/{id}", new { photoUrl = photo, name = "Renomeado" });
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
    }

    [Fact]
    public async Task Legacy_photo_of_own_user_is_accepted_on_create_and_on_update()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var client = api.ClientFor(h.User);
        var legacy = await InsertLegacyPhotoAsync(h.User.Id);

        var create = await client.PostAsJsonAsync("/api/inventory/items",
            new { householdId = h.Id, name = "Foto legada", photoUrl = legacy });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.Content.ReadFromJsonAsync<ApiEnvelope<InventoryItemDto>>())!.Data!.Id;

        var update = await client.PutAsJsonAsync($"/api/inventory/items/{id}", new { name = "Foto legada 2" });
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
    }

    [Fact]
    public async Task Legacy_photo_owned_by_another_user_is_rejected_on_create()
    {
        await api.ResetAsync();
        var mine = await Seed.CreateHouseholdAsync(api);
        var other = await Seed.CreateHouseholdAsync(api);
        var foreignLegacy = await InsertLegacyPhotoAsync(other.User.Id);

        var res = await api.ClientFor(mine.User).PostAsJsonAsync("/api/inventory/items",
            new { householdId = mine.Id, name = "Foto alheia", photoUrl = foreignLegacy });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(0, await ItemCountNamed("Foto alheia"));
    }

    [Fact]
    public async Task Legacy_photo_owned_by_another_user_is_rejected_on_update_and_item_keeps_photo()
    {
        await api.ResetAsync();
        var mine = await Seed.CreateHouseholdAsync(api);
        var other = await Seed.CreateHouseholdAsync(api);
        var foreignLegacy = await InsertLegacyPhotoAsync(other.User.Id);
        var client = api.ClientFor(mine.User);
        var create = await client.PostAsJsonAsync("/api/inventory/items",
            new { householdId = mine.Id, name = "Sem foto" });
        var id = (await create.Content.ReadFromJsonAsync<ApiEnvelope<InventoryItemDto>>())!.Data!.Id;

        var res = await client.PutAsJsonAsync($"/api/inventory/items/{id}", new { photoUrl = foreignLegacy });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Null(await api.QueryAsync(db => db.InventoryItems.AsNoTracking()
            .Where(i => i.Id == id).Select(i => i.PhotoUrl).SingleAsync()));
    }

    [Fact]
    public async Task Legacy_photo_without_storage_row_is_rejected()
    {
        await api.ResetAsync();
        var h = await Seed.CreateHouseholdAsync(api);
        var unknown = $"items/sem-dono-{Guid.NewGuid():N}.jpg";

        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/inventory/items",
            new { householdId = h.Id, name = "Foto sem dono", photoUrl = unknown });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Photo_prefixed_with_another_household_id_is_rejected()
    {
        await api.ResetAsync();
        var mine = await Seed.CreateHouseholdAsync(api);
        var other = await Seed.CreateHouseholdAsync(api);

        var res = await api.ClientFor(mine.User).PostAsJsonAsync("/api/inventory/items",
            new { householdId = mine.Id, name = "Prefixo alheio", photoUrl = $"{other.Id}/foto.jpg" });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(0, await ItemCountNamed("Prefixo alheio"));
    }
}
