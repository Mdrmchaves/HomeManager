using HomeManager.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

McpSettings settings;
try
{
    settings = McpSettings.Load(Environment.GetEnvironmentVariable);
}
catch (InvalidOperationException ex)
{
    Console.Error.WriteLine($"homemanager-mcp: {ex.Message}");
    return 1;
}

var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { Args = args });

// stdout carries the MCP protocol, so every log line goes to stderr.
builder.Logging
    .SetMinimumLevel(LogLevel.Warning)
    .AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddPantryMcpServer(settings).WithStdioServerTransport();

await builder.Build().RunAsync();
return 0;
