using System.Net;
using System.Net.Http.Json;
using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace HomeManager.API.Tests.Tasks.Support;

/// <summary>Helpers HTTP e de consulta ao banco usados pelos testes de Tasks (só nesta pasta).</summary>
internal static class TaskHttp
{
    /// <summary>Data de vencimento gravada pelo backend: meio-dia UTC do dia alvo.</summary>
    public static DateTime Noon(DateOnly day) => day.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);

    public static DateOnly Date(string yyyyMmDd) => DateOnly.ParseExact(yyyyMmDd, "yyyy-MM-dd");

    public static async Task<TaskResponse> CreateAsync(HttpClient client, object body)
    {
        var res = await client.PostAsJsonAsync("/api/tasks", body);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<TaskResponse>>())!.Data!;
    }

    public static async Task<TaskResponse> GetByIdAsync(HttpClient client, Guid id)
    {
        var res = await client.GetAsync($"/api/tasks/{id}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<TaskResponse>>())!.Data!;
    }

    public static async Task<TaskResponse> UpdateAsync(HttpClient client, Guid id, object body)
    {
        var res = await client.PutAsJsonAsync($"/api/tasks/{id}", body);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<TaskResponse>>())!.Data!;
    }

    public static async Task<TaskResponse> CompleteAsync(HttpClient client, Guid id)
    {
        var res = await client.PostAsync($"/api/tasks/{id}/complete", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<TaskResponse>>())!.Data!;
    }

    public static async Task<TaskResponse> ReopenAsync(HttpClient client, Guid id)
    {
        var res = await client.PostAsync($"/api/tasks/{id}/reopen", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<TaskResponse>>())!.Data!;
    }

    public static async Task<List<TaskResponse>> ListAsync(HttpClient client, Guid householdId, DateOnly date)
    {
        var res = await client.GetAsync($"/api/tasks?householdId={householdId}&date={date:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<List<TaskResponse>>>())!.Data!;
    }

    public static async Task<TaskRecurrenceResponse> UpdateRecurrenceAsync(HttpClient client, Guid recurrenceId, object body)
    {
        var res = await client.PutAsJsonAsync($"/api/task-recurrences/{recurrenceId}", body);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<TaskRecurrenceResponse>>())!.Data!;
    }

    /// <summary>Quantas instâncias da série existem com vencimento nesse dia (consulta direta ao banco).</summary>
    public static Task<int> SeriesCountAsync(ApiFactory api, Guid recurrenceId, DateOnly day)
    {
        var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = start.AddDays(1);
        return api.QueryAsync(db => db.Tasks.CountAsync(t =>
            t.RecurrenceId == recurrenceId && t.DueDate >= start && t.DueDate < end));
    }

    /// <summary>Quantas instâncias da série existem no banco, em qualquer data.</summary>
    public static Task<int> SeriesTotalAsync(ApiFactory api, Guid recurrenceId) =>
        api.QueryAsync(db => db.Tasks.CountAsync(t => t.RecurrenceId == recurrenceId));

    public static Task<bool> IsRecurrenceActiveAsync(ApiFactory api, Guid recurrenceId) =>
        api.QueryAsync(db => db.TaskRecurrences.Where(r => r.Id == recurrenceId).Select(r => r.IsActive).SingleAsync());
}
