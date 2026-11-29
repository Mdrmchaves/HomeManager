using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests;

/// <summary>User B links items in household B to household A's locations, categories, lists, users and photos.</summary>
[Collection(ApiCollection.Name)]
public sealed class InventoryIdorTests(ApiFactory api)
{
    private Seed S => api.Seed;
    private HttpClient Attacker => api.ClientFor(S.B.User);

    public static TheoryData<string> ForeignReferences => ["locationId", "categoryId", "listId", "ownerId", "photoUrl", "legacyPhotoUrl"];

    /// <summary>Request body field + value pointing at household A.</summary>
    private Dictionary<string, object?> ForeignField(string field) => field switch
    {
        "locationId" => new() { ["locationId"] = S.A.LocationId },
        "categoryId" => new() { ["categoryId"] = S.A.CategoryId },
        "listId" => new() { ["listId"] = S.A.ListId },
        "ownerId" => new() { ["ownerId"] = S.A.User.Id },
        "photoUrl" => new() { ["photoUrl"] = $"{S.A.Id}/foto.jpg" },
        "legacyPhotoUrl" => new() { ["photoUrl"] = S.A.LegacyPhotoPath },
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    [Theory]
    [MemberData(nameof(ForeignReferences))]
    public async Task Create_item_with_foreign_reference_returns_404(string field)
    {
        var body = ForeignField(field);
        body["householdId"] = S.B.Id;
        body["name"] = $"ataque-{field}";

        var res = await Attacker.PostAsJsonAsync("/api/inventory/items", body);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.False(await api.QueryAsync(db => db.InventoryItems.AnyAsync(i => i.Name == $"ataque-{field}")));
    }

    [Theory]
    [MemberData(nameof(ForeignReferences))]
    public async Task Update_item_with_foreign_reference_returns_404_and_keeps_item(string field)
    {
        var res = await Attacker.PutAsJsonAsync($"/api/inventory/items/{S.B.ItemId}", ForeignField(field));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        var item = await api.QueryAsync(db => db.InventoryItems.AsNoTracking().SingleAsync(i => i.Id == S.B.ItemId));
        Assert.Equal(S.B.LocationId, item.LocationId);
        Assert.NotEqual(S.A.CategoryId, item.CategoryId);
        Assert.NotEqual(S.A.ListId, item.ListId);
        Assert.NotEqual(S.A.User.Id, item.OwnerId);
        Assert.True(item.PhotoUrl is null || item.PhotoUrl.StartsWith($"{S.B.Id}/") || item.PhotoUrl == S.B.LegacyPhotoPath);
    }

    [Theory]
    [InlineData("../x.jpg")]
    [InlineData("/etc/passwd")]
    [InlineData("https://evil.test/x.jpg")]
    public async Task Create_item_with_malformed_photo_path_returns_404(string photoUrl)
    {
        var res = await Attacker.PostAsJsonAsync("/api/inventory/items", new { householdId = S.B.Id, name = "foto-ruim", photoUrl });
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task Counts_by_location_do_not_leak_foreign_location_name()
    {
        // Simulates dirty data written before the fix: an item of B pointing at A's location.
        var dirtyId = Guid.NewGuid();
        await api.QueryAsync(db => db.Database.ExecuteSqlAsync(
            $"insert into inventory.items (id, household_id, name, location_id, status, created_at, updated_at) values ({dirtyId}, {S.B.Id}, 'sujo', {S.A.LocationId}, 'active', now(), now())"));

        var body = await Attacker.GetStringAsync($"/api/inventory/items/counts/by-location?householdId={S.B.Id}");

        Assert.DoesNotContain(S.A.LocationName, body);
        await api.QueryAsync(db => db.Database.ExecuteSqlAsync($"delete from inventory.items where id = {dirtyId}"));
    }

    [Fact]
    public async Task Create_and_update_with_own_references_succeed()
    {
        var create = await Attacker.PostAsJsonAsync("/api/inventory/items", new
        {
            householdId = S.B.Id, name = "legitimo",
            locationId = S.B.LocationId, categoryId = S.B.CategoryId, listId = S.B.ListId, ownerId = S.B.User.Id,
            photoUrl = $"{S.B.Id}/foto.jpg",
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var legacy = await Attacker.PostAsJsonAsync("/api/inventory/items", new { householdId = S.B.Id, name = "legado", photoUrl = S.B.LegacyPhotoPath });
        Assert.Equal(HttpStatusCode.Created, legacy.StatusCode);

        var update = await Attacker.PutAsJsonAsync($"/api/inventory/items/{S.B.ItemId}", new { categoryId = S.B.CategoryId });
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
    }
}

[Collection(ApiCollection.Name)]
public sealed class PantryIdorTests(ApiFactory api)
{
    private Seed S => api.Seed;
    private HttpClient Attacker => api.ClientFor(S.B.User);

    [Theory]
    [InlineData("locationId")]
    [InlineData("categoryId")]
    public async Task Create_pantry_item_with_foreign_reference_returns_404(string field)
    {
        var body = new Dictionary<string, object?>
        {
            ["householdId"] = S.B.Id, ["name"] = $"ataque-{field}", ["quantity"] = 1,
            [field] = field == "locationId" ? S.A.LocationId : S.A.CategoryId,
        };

        var res = await Attacker.PostAsJsonAsync("/api/pantry/items", body);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.False(await api.QueryAsync(db => db.PantryItems.AnyAsync(p => p.Name == $"ataque-{field}")));
    }

    [Theory]
    [InlineData("locationId")]
    [InlineData("categoryId")]
    public async Task Update_pantry_item_with_foreign_reference_returns_404_and_keeps_item(string field)
    {
        var body = new Dictionary<string, object?> { [field] = field == "locationId" ? S.A.LocationId : S.A.CategoryId };

        var res = await Attacker.PutAsJsonAsync($"/api/pantry/items/{S.B.PantryItemId}", body);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        var item = await api.QueryAsync(db => db.PantryItems.AsNoTracking().SingleAsync(p => p.Id == S.B.PantryItemId));
        Assert.NotEqual(S.A.LocationId, item.LocationId);
        Assert.NotEqual(S.A.CategoryId, item.CategoryId);
    }

    [Fact]
    public async Task Create_and_update_with_own_references_succeed()
    {
        var create = await Attacker.PostAsJsonAsync("/api/pantry/items",
            new { householdId = S.B.Id, name = "feijao", quantity = 2, locationId = S.B.LocationId, categoryId = S.B.CategoryId });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var update = await Attacker.PutAsJsonAsync($"/api/pantry/items/{S.B.PantryItemId}", new { locationId = S.B.LocationId });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
    }
}

[Collection(ApiCollection.Name)]
public sealed class TaskIdorTests(ApiFactory api)
{
    private Seed S => api.Seed;
    private HttpClient Attacker => api.ClientFor(S.B.User);

    [Fact]
    public async Task Create_task_assigned_to_foreign_user_returns_404()
    {
        var res = await Attacker.PostAsJsonAsync("/api/tasks", new { householdId = S.B.Id, title = "ataque", assigneeId = S.A.User.Id });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.False(await api.QueryAsync(db => db.Tasks.AnyAsync(t => t.Title == "ataque")));
    }

    [Fact]
    public async Task Create_recurring_task_assigned_to_foreign_user_returns_404()
    {
        var res = await Attacker.PostAsJsonAsync("/api/tasks",
            new { householdId = S.B.Id, title = "ataque-rec", assigneeId = S.A.User.Id, recurrencePattern = "daily" });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.False(await api.QueryAsync(db => db.TaskRecurrences.AnyAsync(r => r.AssigneeId == S.A.User.Id)));
    }

    [Fact]
    public async Task Update_task_assigned_to_foreign_user_returns_404_and_keeps_task()
    {
        var res = await Attacker.PutAsJsonAsync($"/api/tasks/{S.B.TaskId}", new { assigneeId = S.A.User.Id });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.NotEqual(S.A.User.Id, await api.QueryAsync(db => db.Tasks.Where(t => t.Id == S.B.TaskId).Select(t => t.AssigneeId).SingleAsync()));
    }

    [Fact]
    public async Task Update_recurrence_assigned_to_foreign_user_returns_404_and_keeps_recurrence()
    {
        var res = await Attacker.PutAsJsonAsync($"/api/task-recurrences/{S.B.RecurrenceId}", new { assigneeId = S.A.User.Id });

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.NotEqual(S.A.User.Id, await api.QueryAsync(db => db.TaskRecurrences.Where(r => r.Id == S.B.RecurrenceId).Select(r => r.AssigneeId).SingleAsync()));
    }

    [Fact]
    public async Task Foreign_task_is_not_reachable()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Attacker.GetAsync($"/api/tasks/{S.A.TaskId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Attacker.PutAsJsonAsync($"/api/tasks/{S.A.TaskId}", new { title = "x" })).StatusCode);
    }

    [Fact]
    public async Task Assigning_to_own_member_succeeds()
    {
        var create = await Attacker.PostAsJsonAsync("/api/tasks", new { householdId = S.B.Id, title = "legitima", assigneeId = S.B.User.Id });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var update = await Attacker.PutAsJsonAsync($"/api/task-recurrences/{S.B.RecurrenceId}", new { assigneeId = S.B.User.Id });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
    }
}
