# Project memory

## Project
- This repository was initialized as a minimal .NET F# console application on 2026-12-01.
- The project-specific agent instructions are in `AGENTS.md`.
- F# conventions and review heuristics are in `.agents/skills/fsharp-idioms/SKILL.md`.

## Durable decisions
- The analyzer is an F# console engine using FSharp.Compiler.Service plus a VS Code extension written in F# and compiled to JavaScript with Fable.
- The first milestone accepts `.fs`, `.fsx`, and `.fsproj` inputs. Project inputs use MSBuild-evaluated `Compile` items in compile order and project `DefineConstants`, `LangVersion`, and `OtherFlags` for parsing; analysis remains syntax-only and does not build/type-check.
- The CLI and MCP server also accept `.sln` files. Solution analysis discovers referenced `.fsproj` files with `dotnet sln list`, combines their reports, and the MCP server verifies each referenced project remains inside the configured workspace.
- Results are named-binding estimates. Nested local bindings contribute to their enclosing binding and are not listed separately. See `README.md` for the scoring rules and unsupported metric cases.
- Unsupported declaration patterns are reported by line; parser diagnostics and expected file-access failures are surfaced by the CLI.
- The tests cover scoring rules, nested decisions/modules, unsupported patterns, parser/file errors, CLI validation, project compile order/defines, solution aggregation, and MCP workspace checks. Run them with `dotnet test test/Complexity.Tests/Complexity.Tests.fsproj` and `dotnet test test/Complexity.MCP.Tests/Complexity.MCP.Tests.fsproj`.
- Source projects live under `src/<project>` and test projects under `test/<test-project>`.
- The first VS Code release reports configurable threshold warnings in Problems, provides explicit project analysis and a summary webview, and reanalyzes F# files on save. Build/package with `npm run package --prefix src/Complexity.VSCode`.
- Prefer focused changes and explicit F# domain modeling; see `AGENTS.md` for working conventions.

## Notes for future sessions
- Add dated entries here only for durable decisions, project constraints, and verified discoveries.
- Do not record credentials, personal data, or transient task state.
