# F# Complexity MCP server

This local stdio server makes the F# Complexity analyzer available as an MCP
tool. It exposes `analyze_project`, which accepts a workspace-relative `.fsproj`
or `.sln` path and returns per-function cyclomatic and cognitive scores, source
locations, unsupported binding lines, and parser diagnostics as JSON. Solutions
are analyzed by combining the results from their referenced F# projects.

## Build and run

Requires the .NET 10 SDK. From the repository root:

```powershell
dotnet build src/Complexity.MCP/Complexity.MCP.fsproj
dotnet run --no-build --project src/Complexity.MCP/Complexity.MCP.fsproj -- --workspace-root <workspace-directory>
```

The server communicates over standard input and output. Logs are sent to
standard error. The path passed to the tool must be relative to the workspace
root and resolve to an existing `.fsproj` or `.sln` within that root. For a
solution, every referenced F# project must also resolve inside the workspace.
Invalid paths and project-analysis failures are returned as MCP tool errors.

## VS Code Copilot configuration

Add a server entry to the MCP configuration used by your VS Code Copilot
installation. Replace the project path with the location of this repository:

```json
{
  "servers": {
    "fsharp-complexity": {
      "type": "stdio",
      "command": "dotnet",
      "args": [
        "run",
        "--no-build",
        "--project",
        "C:/path/to/Complexity/src/Complexity.MCP/Complexity.MCP.fsproj",
        "--",
        "--workspace-root",
        "${workspaceFolder}"
      ]
    }
  }
}
```

After saving the MCP configuration, restart or reconnect the server and enable
the `analyze_project` tool for the chat session.
