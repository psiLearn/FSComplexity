# Complexity

A first-release F# complexity analyzer with a VS Code extension and an F#
Compiler Service command-line engine.

## Run

```powershell
code src/Complexity.VSCode
```

Open the extension folder in VS Code and press **F5** to start an Extension
Development Host. In the host, open a folder containing an F# project, then run
**F# Complexity: Analyze Active Project** from the Command Palette. Analysis
also runs when an F# file is saved. Function warnings appear in Problems and
analysis counts appear in the **F# Complexity** Output channel. The project
summary opens in a VS Code webview panel. Only functions above configured
thresholds appear in Problems.

The extension implementation is written in F# and compiled to JavaScript with
Fable. It requires the .NET 10 runtime. For repository development, it uses the
local analyzer project and .NET SDK. To build/package the extension:

```powershell
npm install --prefix src/Complexity.VSCode
npm run package --prefix src/Complexity.VSCode
```

The extension selects the only `.fsproj` in the workspace or prompts when
several are present. Set `fsharpComplexity.projectPath` to select one
automatically. Thresholds are configurable through
`fsharpComplexity.maxCyclomatic` and `fsharpComplexity.maxCognitive`.

## MCP server

The local F# MCP server exposes the analyzer to compatible AI clients. Build it
with `dotnet build src/Complexity.MCP/Complexity.MCP.fsproj`, then configure the
client to launch it with the following command, replacing the paths:

```powershell
dotnet run --no-build --project <repo>/src/Complexity.MCP/Complexity.MCP.fsproj -- --workspace-root <workspace>
```

The `analyze_project` tool accepts a workspace-relative `.fsproj` or `.sln` path
and returns function scores, source locations, skipped bindings, and parser
diagnostics as JSON. The CLI also accepts `.sln` files. See
[the MCP project README](src/Complexity.MCP/README.md) for a VS Code setup example.

## Scoring rules

- Cyclomatic complexity starts at 1 per named binding. Each `if` and loop adds
  one; a `match`, `match!`, or `function` adds one per clause after the first.
- Cognitive complexity adds 1 for each `if`, loop, `match`, `match!`, or
  `function`, plus the number of enclosing decision bodies. An enclosing
  decision counts once even when multiple bodies contain the nested decision.
- Nested local bindings are not listed separately; their decisions contribute
  to the enclosing named binding's score. Boolean operators, exceptions, and some
  language-specific branching patterns are not yet scored independently.
- FCS parsing alone cannot distinguish every uppercase long-identifier
  declaration from a union-case pattern. Such bindings are skipped and their
  lines are reported; lowercase function/value names are analyzed.
- Parser diagnostics are printed to stderr. Scores from a file with parse
  errors are marked by the diagnostics and the command exits with status 1.
- Unsupported top-level binding patterns are reported by source line instead
  of being silently omitted. File access failures produce a concise error and
  exit status 2.

These are project-specific syntax-based rules, not a claim of compatibility
with an external complexity standard. The analyzer reads project compile order
and selected parsing options from MSBuild; it does not build or type-check.
The command-line engine also supports `.sln` files and direct `.fs` and `.fsx`
analysis.

## Build

```powershell
dotnet build Complexity.sln
```

## Tests

Run the automated scoring examples with:

```powershell
dotnet test test/Complexity.Tests/Complexity.Tests.fsproj
dotnet test test/Complexity.MCP.Tests/Complexity.MCP.Tests.fsproj
```

## Project guidance

- Start with [`AGENTS.md`](AGENTS.md) for repository conventions.
- Use [`.agents/skills/fsharp-idioms/SKILL.md`](.agents/skills/fsharp-idioms/SKILL.md) when writing or reviewing F#.
- Record durable project decisions in [`memory/MEMORY.md`](memory/MEMORY.md).
