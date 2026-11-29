using HomeManager.API.Data;
using HomeManager.API.Models.Finance;
using HomeManager.API.Models.Inventory;
using HomeManager.API.Models.Shared;
using HomeManager.API.Models.Tasks;
using Microsoft.EntityFrameworkCore;
using TaskEntity = HomeManager.API.Models.Tasks.Task;

namespace HomeManager.API.Tests.Infrastructure;

public sealed record TestUser(Guid Id, string Email);

/// <summary>Per-household fixture data.</summary>
public sealed class HouseholdData
{
    public required Guid Id { get; init; }
    public required TestUser User { get; init; }
    public required Guid AccountId { get; init; }
    public required Guid SecondAccountId { get; init; }
    public required Guid PlanningItemId { get; init; }
    public required Guid TransactionId { get; init; }
    public required Guid LocationId { get; init; }
    public required Guid CategoryId { get; init; }
    public required Guid ListId { get; init; }
    public required Guid ItemId { get; init; }
    public required Guid PantryItemId { get; init; }
    public required Guid TaskId { get; init; }
    public required Guid RecurrenceId { get; init; }
    public required string LegacyPhotoPath { get; init; }
    public required string LocationName { get; init; }
}

/// <summary>
/// Two isolated households: A (victim) and B (attacker). Each user is a member of their own household only.
/// </summary>
public sealed class Seed
{
    public const decimal InitialBalance = 1000m;
    public const int InitialInstallmentsPaid = 2;

    public required HouseholdData A { get; init; }
    public required HouseholdData B { get; init; }

    public static async Task<Seed> CreateAsync(ApplicationDbContext db)
    {
        var a = await CreateHouseholdAsync(db, "A");
        var b = await CreateHouseholdAsync(db, "B");
        return new Seed { A = a, B = b };
    }

    private static async Task<HouseholdData> CreateHouseholdAsync(ApplicationDbContext db, string tag)
    {
        var user = new User { Id = Guid.NewGuid(), Email = $"user-{tag.ToLowerInvariant()}@test.invalid", Name = $"User {tag}" };
        var household = new Household { Id = Guid.NewGuid(), Name = $"Casa {tag}", InviteCode = $"TEST000{tag}", DefaultCurrency = "BRL" };
        db.Users.Add(user);
        db.Households.Add(household);
        db.HouseholdUsers.Add(new HouseholdUser { UserId = user.Id, HouseholdId = household.Id, Role = "owner" });

        var account = new FinanceAccount { Id = Guid.NewGuid(), HouseholdId = household.Id, OwnerId = user.Id, Name = $"Conta {tag}", Balance = InitialBalance };
        var account2 = new FinanceAccount { Id = Guid.NewGuid(), HouseholdId = household.Id, OwnerId = user.Id, Name = $"Conta 2 {tag}", Balance = InitialBalance };
        var planning = new FinancePlanningItem
        {
            Id = Guid.NewGuid(), HouseholdId = household.Id, Description = $"Parcela {tag}", Amount = 50m,
            Type = "installment", TotalInstallments = 10, InstallmentsPaid = InitialInstallmentsPaid,
        };
        var tx = new FinanceTransaction
        {
            Id = Guid.NewGuid(), HouseholdId = household.Id, CreatedBy = user.Id, AccountId = account.Id,
            Description = $"Despesa {tag}", Amount = 10m, Currency = "BRL", Date = new DateOnly(2026, 11, 1),
            RefMonth = "2026-11", Type = "expense", Category = "lf",
        };
        db.FinanceAccounts.AddRange(account, account2);
        db.FinancePlanningItems.Add(planning);
        db.FinanceTransactions.Add(tx);

        var location = new Location { Id = Guid.NewGuid(), HouseholdId = household.Id, Name = $"Local secreto {tag}" };
        var category = new Category { Id = Guid.NewGuid(), HouseholdId = household.Id, Name = $"Categoria {tag}", Type = "inventory" };
        var list = new ItemList { Id = Guid.NewGuid(), HouseholdId = household.Id, Name = $"Lista {tag}", Type = "inventory" };
        var item = new InventoryItem { Id = Guid.NewGuid(), HouseholdId = household.Id, Name = $"Item {tag}", LocationId = location.Id };
        var pantry = new PantryItem { Id = Guid.NewGuid(), HouseholdId = household.Id, Name = $"Arroz {tag}", Quantity = 1 };
        db.Locations.Add(location);
        db.Categories.Add(category);
        db.ItemLists.Add(list);
        db.InventoryItems.Add(item);
        db.PantryItems.Add(pantry);

        var recurrence = new TaskRecurrence { Id = Guid.NewGuid(), HouseholdId = household.Id, Pattern = "daily", CreatedBy = user.Id };
        var task = new TaskEntity { Id = Guid.NewGuid(), HouseholdId = household.Id, Title = $"Tarefa {tag}", CreatedBy = user.Id };
        db.TaskRecurrences.Add(recurrence);
        db.Tasks.Add(task);

        await db.SaveChangesAsync();

        var legacyPhoto = $"items/legacy-{tag.ToLowerInvariant()}-{Guid.NewGuid():N}.jpg";
        await db.Database.ExecuteSqlAsync(
            $"insert into storage.objects (bucket_id, name, owner) values ('item-photos', {legacyPhoto}, {user.Id})");

        return new HouseholdData
        {
            Id = household.Id,
            User = new TestUser(user.Id, user.Email),
            AccountId = account.Id,
            SecondAccountId = account2.Id,
            PlanningItemId = planning.Id,
            TransactionId = tx.Id,
            LocationId = location.Id,
            CategoryId = category.Id,
            ListId = list.Id,
            ItemId = item.Id,
            PantryItemId = pantry.Id,
            TaskId = task.Id,
            RecurrenceId = recurrence.Id,
            LegacyPhotoPath = legacyPhoto,
            LocationName = location.Name,
        };
    }
}
