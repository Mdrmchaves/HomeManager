using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HomeManager.API.Models.Tasks;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using TaskEntity = HomeManager.API.Models.Tasks.Task;

namespace HomeManager.API.Tests.Planning.Support;

/// <summary>Private helpers shared by the Planning integration tests (never touches shared infrastructure).</summary>
internal static class PlanningTestSupport
{
    public static DateTimeOffset Utc(string iso) =>
        DateTimeOffset.Parse(iso, null, System.Globalization.DateTimeStyles.AssumeUniversal);

    /// <summary>Due dates are stored at 12:00 UTC of the target day.</summary>
    public static DateTime DueAt(int y, int m, int d) => new(y, m, d, 12, 0, 0, DateTimeKind.Utc);

    public static object FixedBody(IsolatedHousehold h, string description = "Aluguel", int? day = 20, decimal amount = 200m) => new
    {
        householdId = h.Id, description, amount, currency = "BRL", type = "fixed", dayOfMonth = day,
    };

    public static object InstallmentBody(IsolatedHousehold h, string description = "Sofa", int? day = 20,
        int? total = 4, int paid = 0, decimal amount = 100m) => new
    {
        householdId = h.Id, description, amount, currency = "BRL", type = "installment",
        dayOfMonth = day, totalInstallments = total, installmentsPaid = paid,
    };

    public static object UpdateBody(string description, string type, int? day, int? total = null, int paid = 0,
        bool isActive = true, decimal amount = 200m) => new
    {
        description, amount, currency = "BRL", type, dayOfMonth = day,
        totalInstallments = total, installmentsPaid = paid, isActive,
    };

    public static async System.Threading.Tasks.Task<Guid> CreateItemAsync(ApiFactory api, IsolatedHousehold h, object body)
    {
        var res = await api.ClientFor(h.User).PostAsJsonAsync("/api/planning", body);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("data").GetProperty("id").GetGuid();
    }

    public static async System.Threading.Tasks.Task UpdateItemAsync(
        ApiFactory api, IsolatedHousehold h, Guid itemId, object body)
    {
        var res = await api.ClientFor(h.User).PutAsJsonAsync($"/api/planning/{itemId}", body);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    public static System.Threading.Tasks.Task<List<TaskEntity>> TasksOfAsync(ApiFactory api, Guid householdId) =>
        api.QueryAsync(db => db.Tasks.Where(t => t.HouseholdId == householdId)
            .OrderBy(t => t.DueDate).ThenBy(t => t.CreatedAt).ToListAsync());

    public static System.Threading.Tasks.Task<List<TaskEntity>> TasksOfRecurrenceAsync(ApiFactory api, Guid recurrenceId) =>
        api.QueryAsync(db => db.Tasks.Where(t => t.RecurrenceId == recurrenceId)
            .OrderBy(t => t.DueDate).ThenBy(t => t.CreatedAt).ToListAsync());

    public static System.Threading.Tasks.Task<TaskRecurrence> RecurrenceAsync(ApiFactory api, Guid recurrenceId) =>
        api.QueryAsync(db => db.TaskRecurrences.SingleAsync(r => r.Id == recurrenceId));

    public static async System.Threading.Tasks.Task<Guid?> ItemRecurrenceIdAsync(ApiFactory api, Guid itemId) =>
        (await api.QueryAsync(db => db.FinancePlanningItems.SingleAsync(i => i.Id == itemId))).TaskRecurrenceId;

    public static async System.Threading.Tasks.Task CompleteAsync(ApiFactory api, IsolatedHousehold h, Guid taskId)
    {
        var res = await api.ClientFor(h.User).PostAsync($"/api/tasks/{taskId}/complete", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    /// <summary>GET /api/tasks for a day; returns (title, due date, status) of every task in the response.</summary>
    public static async System.Threading.Tasks.Task<List<(string Title, DateTime? Due, string Status)>> GetTasksAsync(
        ApiFactory api, IsolatedHousehold h, string date)
    {
        var res = await api.ClientFor(h.User).GetAsync($"/api/tasks?householdId={h.Id}&date={date}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("data").EnumerateArray()
            .Select(e => (
                e.GetProperty("title").GetString()!,
                e.TryGetProperty("dueDate", out var d) && d.ValueKind == JsonValueKind.String ? d.GetDateTime() : (DateTime?)null,
                e.GetProperty("status").GetString()!))
            .ToList();
    }
}
