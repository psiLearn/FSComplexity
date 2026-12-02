# Complexity

A small F# console analyzer for the first milestone of an F# complexity tool.
It uses FSharp.Compiler.Service to parse F# source files and reports
syntax-based estimates for named module-level bindings.

## Run

```powershell
dotnet run --project src/Complexity/Complexity.fsproj
```

Pass one `.fs`/`.fsx` source file or an `.fsproj` project:

```powershell
dotnet run --project src/Complexity/Complexity.fsproj -- path\to\SomeFile.fs
dotnet run --project src/Complexity/Complexity.fsproj -- path\to\SomeProject.fsproj
```

For project files, the analyzer asks MSBuild for the evaluated `Compile` items
and analyzes them in that order. It also uses the project's `DefineConstants`,
`LangVersion`, and `OtherFlags` for parsing. This supports syntax analysis in
project context; it does not build or type-check the project.

## Initial scoring rules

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

These are project-specific initial rules, not a claim of compatibility with a
particular external complexity standard. Treat results as estimates until the
rules have broader examples and tests. The F# Compiler Service exposes syntax
tree processing and compiler-hosting APIs for tools, so this is a standalone
tool built on that service rather than an in-process compiler plugin.

## Build

```powershell
dotnet build Complexity.sln
```

## Scoring checks

Run the automated scoring examples with:

```powershell
dotnet test test/Complexity.Tests/Complexity.Tests.fsproj
```

## Project guidance

- Start with [`AGENTS.md`](AGENTS.md) for repository conventions.
- Use [`.agents/skills/fsharp-idioms/SKILL.md`](.agents/skills/fsharp-idioms/SKILL.md) when writing or reviewing F#.
- Record durable project decisions in [`memory/MEMORY.md`](memory/MEMORY.md).
