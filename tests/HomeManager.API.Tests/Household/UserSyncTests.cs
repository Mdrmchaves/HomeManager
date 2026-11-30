using System.Net;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests;

/// <summary>UserSyncMiddleware: the first authenticated request creates the row in shared.users, later ones do not duplicate it.</summary>
[Collection(ApiCollection.Name)]
public sealed class UserSyncTests(ApiFactory api)
{
    private static TestUser NewAuthenticatedUser() =>
        new(Guid.NewGuid(), $"sync-{Guid.NewGuid():N}@test.invalid");

    private Task<int> UserRowCount(Guid userId) =>
        api.QueryAsync(db => db.Users.CountAsync(u => u.Id == userId));

    [Fact]
    public async Task First_request_of_new_user_creates_row_in_users()
    {
        await api.ResetAsync();
        var user = NewAuthenticatedUser();
        Assert.Equal(0, await UserRowCount(user.Id));

        var res = await api.ClientFor(user).GetAsync("/api/household");

        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var row = await api.QueryAsync(db => db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id));
        Assert.Equal(user.Email, row.Email);
        // The test client sends no "name" claim, so the name falls back to the local part of the email.
        Assert.Equal(user.Email.Split('@')[0], row.Name);
    }

    [Fact]
    public async Task Second_request_of_same_user_does_not_duplicate_row()
    {
        await api.ResetAsync();
        var user = NewAuthenticatedUser();
        var client = api.ClientFor(user);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/household")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/household")).StatusCode);

        Assert.Equal(1, await UserRowCount(user.Id));
    }
}
