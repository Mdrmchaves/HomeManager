using System.Security.Claims;
using HomeManager.API.Models;
using HomeManager.API.Models.DTOs;
using HomeManager.API.Models.DTOs.Requests;
using HomeManager.API.Services.Tasks;
using HomeManager.API.Services.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HomeManager.API.Controllers;

[ApiController]
[Route("api/tasks")]
[Authorize]
public class TaskController : ControllerBase
{
    private readonly ITaskService m_taskService;

    public TaskController(ITaskService taskService)
    {
        m_taskService = taskService;
    }

    private Guid GetUserId()
    {
        var userIdClaim =
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;

        if (string.IsNullOrEmpty(userIdClaim))
            throw new UnauthorizedAccessException("User ID not found in token");

        return Guid.Parse(userIdClaim);
    }

    // GET: api/tasks?householdId={guid}&date={yyyy-MM-dd}
    [HttpGet]
    public async System.Threading.Tasks.Task<ActionResult<ApiResponse<List<TaskResponse>>>> GetTasksByDate(
        [FromQuery] Guid householdId,
        [FromQuery] DateOnly date
    )
    {
        if (householdId == Guid.Empty)
            return BadRequest(ApiResponse<List<TaskResponse>>.ErrorResponse(
                "O parâmetro householdId é obrigatório"
            ));

        var result = await m_taskService.GetTasksByDateAsync(householdId, GetUserId(), date);

        if (!result.Success)
        {
            if (result.Message == "Forbidden")
                return Forbid();
            return StatusCode(500, result);
        }

        return Ok(result);
    }

    // GET: api/tasks/{id}
    [HttpGet("{id}")]
    public async System.Threading.Tasks.Task<ActionResult<ApiResponse<TaskResponse>>> GetTask(Guid id)
    {
        var result = await m_taskService.GetTaskAsync(id, GetUserId());

        if (!result.Success)
            return NotFound();

        return Ok(result);
    }

    // POST: api/tasks
    [HttpPost]
    public async System.Threading.Tasks.Task<ActionResult<ApiResponse<TaskResponse>>> CreateTask(
        CreateTaskRequest request
    )
    {
        var result = await m_taskService.CreateTaskAsync(request, GetUserId());

        if (!result.Success)
        {
            if (result.Message == "Forbidden")
                return Forbid();
            if (result.Message == HouseholdScope.NotFound)
                return NotFound(result);
            return BadRequest(result);
        }

        return CreatedAtAction(nameof(GetTask), new { id = result.Data!.Id }, result);
    }

    // PUT: api/tasks/{id}
    [HttpPut("{id}")]
    public async System.Threading.Tasks.Task<ActionResult<ApiResponse<TaskResponse>>> UpdateTask(
        Guid id,
        UpdateTaskRequest request
    )
    {
        var result = await m_taskService.UpdateTaskAsync(id, request, GetUserId());

        if (!result.Success)
            return NotFound();

        return Ok(result);
    }

    // DELETE: api/tasks/{id}
    [HttpDelete("{id}")]
    public async System.Threading.Tasks.Task<IActionResult> DeleteTask(Guid id)
    {
        var result = await m_taskService.DeleteTaskAsync(id, GetUserId());

        if (!result.Success)
            return NotFound();

        return NoContent();
    }

    // POST: api/tasks/{id}/complete
    [HttpPost("{id}/complete")]
    public async System.Threading.Tasks.Task<ActionResult<ApiResponse<TaskResponse>>> CompleteTask(Guid id)
    {
        var result = await m_taskService.CompleteTaskAsync(id, GetUserId());

        if (!result.Success)
            return NotFound();

        return Ok(result);
    }

    // POST: api/tasks/{id}/reopen
    [HttpPost("{id}/reopen")]
    public async System.Threading.Tasks.Task<ActionResult<ApiResponse<TaskResponse>>> ReopenTask(Guid id)
    {
        var result = await m_taskService.ReopenTaskAsync(id, GetUserId());

        if (!result.Success)
            return NotFound();

        return Ok(result);
    }

    // PUT: api/task-recurrences/{id}
    [HttpPut("/api/task-recurrences/{id}")]
    public async System.Threading.Tasks.Task<ActionResult<ApiResponse<TaskRecurrenceResponse>>> UpdateRecurrence(
        Guid id,
        UpdateTaskRecurrenceRequest request
    )
    {
        var result = await m_taskService.UpdateRecurrenceAsync(id, request, GetUserId());

        if (!result.Success)
            return NotFound();

        return Ok(result);
    }

    // DELETE: api/task-recurrences/{id}
    [HttpDelete("/api/task-recurrences/{id}")]
    public async System.Threading.Tasks.Task<IActionResult> DeleteRecurrence(Guid id)
    {
        var result = await m_taskService.DeleteRecurrenceAsync(id, GetUserId());

        if (!result.Success)
            return NotFound();

        return NoContent();
    }
}
