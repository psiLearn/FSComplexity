# F# Complexity for VS Code

Analyze F# project functions and see complexity warnings in VS Code's Problems
panel. The summary command opens a project summary panel.

## Use

- Open a folder containing one or more `.fsproj` files.
- Run **F# Complexity: Analyze Active Project** from the Command Palette, or
  save an F# file to reanalyze.
- With multiple projects, choose one when prompted. Set
  `fsharpComplexity.projectPath` to a workspace relative `.fsproj` to select it
  automatically.
- View functions above the configured limits in **Problems**. Run details and
  a message when there are no warnings appear in the **F# Complexity** Output
  channel. **F# Complexity: Show Project Summary** also opens the summary panel.

The extension is written in F# and compiled to JavaScript with Fable. It
requires the .NET 10 runtime. When running from this repository,
it uses the adjacent analyzer project and therefore requires the .NET SDK.
Packaging builds the analyzer into the extension's `server` directory.

## Settings

| Setting | Default | Behavior |
| --- | ---: | --- |
| `fsharpComplexity.projectPath` | `""` | Project path relative to the workspace root; empty prompts when multiple projects exist. |
| `fsharpComplexity.maxCyclomatic` | `10` | Warn when a function's cyclomatic complexity is greater than this value. |
| `fsharpComplexity.maxCognitive` | `15` | Warn when a function's cognitive complexity is greater than this value. |

## Scoring rules

- Cyclomatic complexity starts at 1 per named binding. Each `if` and loop adds
  one; a `match`, `match!`, or `function` adds one per clause after the first.
- Cognitive complexity adds 1 per `if`, loop, match, or function decision, plus
  one for each enclosing decision body. An enclosing decision counts once even
  when several of its bodies contain the nested decision.
- Nested local bindings contribute to their enclosing named binding and are
  not listed as separate functions.
- Boolean operators, exceptions, and some F# branching constructs are not yet
  counted independently. These syntax-based estimates do not require a
  successful project build or type check.

## Develop and package

```powershell
npm install
npm run compile
npm run package
```

Open this directory in VS Code and press **F5** to launch an Extension
Development Host.
