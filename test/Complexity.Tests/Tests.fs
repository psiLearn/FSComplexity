module Tests

open System
open System.Diagnostics
open System.IO
open System.Text.Json
open Xunit

let analyze (source: string) =
    let file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".fsx")
    File.WriteAllText(file, source)

    try
        Program.analyzeFile file |> Async.RunSynchronously
    finally
        File.Delete file

let runCli arguments =
    let startInfo = ProcessStartInfo("dotnet")
    startInfo.ArgumentList.Add("run")
    startInfo.ArgumentList.Add("--no-build")
    startInfo.ArgumentList.Add("--project")
    startInfo.ArgumentList.Add("src/Complexity/Complexity.fsproj")
    startInfo.ArgumentList.Add("--")
    arguments |> List.iter startInfo.ArgumentList.Add
    startInfo.WorkingDirectory <- Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "..", ".."))
    startInfo.UseShellExecute <- false
    startInfo.RedirectStandardOutput <- true
    startInfo.RedirectStandardError <- true
    startInfo.CreateNoWindow <- true

    use childProcess = new Process(StartInfo = startInfo)
    childProcess.Start() |> ignore
    let outputTask = childProcess.StandardOutput.ReadToEndAsync()
    let errorTask = childProcess.StandardError.ReadToEndAsync()
    childProcess.WaitForExit()

    childProcess.ExitCode, outputTask.Result, errorTask.Result

[<Fact>]
let ``scores if expressions and nested branches`` () =
    let source =
        """
let simple x = if x then 1 else 0
let nested x = if x then (if x then 1 else 0) else 0
"""

    let report = analyze source
    let bindings, skipped, diagnostics = report.Bindings, report.SkippedBindingLines, report.Diagnostics
    let scores = bindings |> List.map (fun binding -> binding.Name, (binding.Cyclomatic, binding.Cognitive)) |> Map.ofList

    Assert.Empty skipped
    Assert.Empty diagnostics
    Assert.Equal((2, 1), scores["simple"])
    Assert.Equal((3, 3), scores["nested"])

[<Fact>]
let ``scores if without else and multiple match clauses`` () =
    let source =
        """
let conditional value = if value then ()
let classify value =
    match value with
    | 0 -> 0
    | 1 -> 1
    | _ -> 2
"""
    let report = analyze source
    let scores = report.Bindings |> List.map (fun binding -> binding.Name, (binding.Cyclomatic, binding.Cognitive)) |> Map.ofList

    Assert.Empty report.Diagnostics
    Assert.Equal((2, 1), scores["conditional"])
    Assert.Equal((3, 1), scores["classify"])

[<Fact>]
let ``scores match alternatives and loops`` () =
    let source =
        """
let classify x =
    match x with
    | 0 -> 0
    | _ -> 1

let iterate xs =
    for x in xs do
        if x then ()
"""

    let report = analyze source
    let bindings, skipped, diagnostics = report.Bindings, report.SkippedBindingLines, report.Diagnostics
    let scores = bindings |> List.map (fun binding -> binding.Name, (binding.Cyclomatic, binding.Cognitive)) |> Map.ofList

    Assert.Empty skipped
    Assert.Empty diagnostics
    Assert.Equal((2, 1), scores["classify"])
    Assert.Equal((3, 3), scores["iterate"])

[<Fact>]
let ``scores function match lambdas`` () =
    let report = analyze "let classify = function | 0 -> 0 | _ -> 1"

    Assert.Empty report.SkippedBindingLines
    Assert.Empty report.Diagnostics
    Assert.Equal((2, 1), report.Bindings |> List.map (fun binding -> binding.Cyclomatic, binding.Cognitive) |> List.head)

[<Fact>]
let ``counts nested local function decisions in the enclosing binding`` () =
    let report = analyze "let outer value = let inner x = if x then 1 else 0 in if value then inner value else 0"
    let score = report.Bindings |> List.find (fun binding -> binding.Name = "outer")

    Assert.Empty report.Diagnostics
    Assert.Equal((3, 2), (score.Cyclomatic, score.Cognitive))

[<Fact>]
let ``counts nested decisions once per enclosing branch`` () =
    let report = analyze "let nested value = if value then (if value then 1 else 0) else 0"
    let score = report.Bindings |> List.find (fun binding -> binding.Name = "nested")

    Assert.Empty report.Diagnostics
    Assert.Equal((3, 3), (score.Cyclomatic, score.Cognitive))

[<Fact>]
let ``counts decisions nested through match and loop bodies`` () =
    let source =
        """
let nested value values =
    match value with
    | true ->
        for item in values do
            if item then ()
    | false -> ()
"""
    let report = analyze source
    let score = report.Bindings |> List.find (fun binding -> binding.Name = "nested")

    Assert.Empty report.Diagnostics
    Assert.Equal((4, 6), (score.Cyclomatic, score.Cognitive))

[<Fact>]
let ``scores while loops and nested matches`` () =
    let source =
        """
let iterate initial =
    let mutable value = initial
    while value do
        match value with
        | true -> value <- false
        | false -> ()
"""
    let report = analyze source
    let score = report.Bindings |> List.find (fun binding -> binding.Name = "iterate")

    Assert.Empty report.Diagnostics
    Assert.Equal((3, 3), (score.Cyclomatic, score.Cognitive))

[<Fact>]
let ``finds bindings in nested modules and records source locations`` () =
    let source =
        """
module Outer =
    let first value = if value then 1 else 0

    module Inner =
        let second = function | true -> 1 | false -> 0
"""
    let report = analyze source
    let bindings = report.Bindings |> List.map (fun binding -> binding.Name, binding.StartLine) |> Map.ofList

    Assert.Empty report.Diagnostics
    Assert.Equal(3, bindings["first"])
    Assert.Equal(6, bindings["second"])

[<Fact>]
let ``does not report union case patterns as binding names`` () =
    let report = analyze "let Some value = Some 1"

    Assert.Empty report.Bindings
    Assert.Equal<int list>([ 1 ], report.SkippedBindingLines |> List.map snd)

[<Fact>]
let ``surfaces parser diagnostics`` () =
    let report = analyze "let broken = if then"

    Assert.NotEmpty report.Diagnostics

[<Fact>]
let ``reports file read failures to the caller`` () =
    let missingFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".fsx")

    Assert.Throws<AggregateException>(fun () ->
        Program.analyzeFile missingFile |> Async.RunSynchronously |> ignore)
    |> ignore

[<Fact>]
let ``CLI reports usage errors with exit code two`` () =
    let exitCode, output, error = runCli []

    Assert.Equal(2, exitCode)
    Assert.Contains("Usage:", error)
    Assert.Empty output

[<Fact>]
let ``CLI rejects unsupported extensions`` () =
    let tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".txt")
    File.WriteAllText(tempFile, "ignored")

    try
        let exitCode, _, error = runCli [ tempFile ]
        Assert.Equal(2, exitCode)
        Assert.Contains("Expected a .fs", error)
    finally
        File.Delete tempFile

[<Fact>]
let ``CLI emits camel case JSON for extension integration`` () =
    let file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".fsx")
    File.WriteAllText(file, "let decide value = if value then 1 else 0")

    try
        let exitCode, output, error = runCli [ "--json"; file ]
        use result = JsonDocument.Parse output
        let binding = result.RootElement.GetProperty("bindings")[0]

        Assert.Equal(0, exitCode)
        Assert.Empty error
        Assert.Equal("decide", binding.GetProperty("name").GetString())
        Assert.Equal(2, binding.GetProperty("cyclomatic").GetInt32())
        Assert.Equal(1, binding.GetProperty("cognitive").GetInt32())
    finally
        File.Delete file

[<Fact>]
let ``uses evaluated project compile order and parse defines`` () =
    let projectDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory projectDirectory |> ignore

    let projectFile = Path.Combine(projectDirectory, "Sample.fsproj")
    let laterFile = Path.Combine(projectDirectory, "Later.fs")
    let earlierFile = Path.Combine(projectDirectory, "Earlier.fs")

    File.WriteAllText(
        projectFile,
        """
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <DefineConstants>PROJECT_SYMBOL</DefineConstants>
    <LangVersion>preview</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Later.fs" />
    <Compile Include="Earlier.fs" />
  </ItemGroup>
</Project>
"""
    )

    File.WriteAllText(
        laterFile,
        """
module Later

let later value = if value then 1 else 0
#if PROJECT_SYMBOL
let fromProjectDefine value = if value then 1 else 0
#endif
"""
    )

    File.WriteAllText(earlierFile, "module Earlier\nlet earlier value = match value with | true -> 1 | _ -> 0")

    try
        let report = Program.analyzeProject projectFile |> Async.RunSynchronously
        let names = report.Bindings |> List.map (fun binding -> binding.Name)

        Assert.Equal<string list>([ "later"; "fromProjectDefine"; "earlier" ], names)
        Assert.Empty report.Diagnostics
    finally
        Directory.Delete(projectDirectory, true)

[<Fact>]
let ``uses saved document text when analyzing a project`` () =
    let projectDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory projectDirectory |> ignore

    let projectFile = Path.Combine(projectDirectory, "Sample.fsproj")
    let sourceFile = Path.Combine(projectDirectory, "Source.fs")

    File.WriteAllText(
        projectFile,
        """
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><Compile Include="Source.fs" /></ItemGroup>
</Project>
"""
    )
    File.WriteAllText(sourceFile, "module Source\nlet fromDisk value = value")

    try
        let editorContents = "module Source\nlet fromEditor value = if value then 1 else 0"
        let report =
            Program.analyzeProjectWithSourceOverride projectFile (Some(sourceFile, editorContents))
            |> Async.RunSynchronously

        Assert.Equal<string list>([ "fromEditor" ], report.Bindings |> List.map (fun binding -> binding.Name))
    finally
        Directory.Delete(projectDirectory, true)

[<Fact>]
let ``analyzes F# projects referenced by a solution`` () =
    let solutionDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory solutionDirectory |> ignore

    let firstProject = Path.Combine(solutionDirectory, "First.fsproj")
    let secondProject = Path.Combine(solutionDirectory, "Second.fsproj")
    let firstSource = Path.Combine(solutionDirectory, "First.fs")
    let secondSource = Path.Combine(solutionDirectory, "Second.fs")
    let solution = Path.Combine(solutionDirectory, "Sample.sln")

    let projectContents compileFile =
        String.concat Environment.NewLine
            [ "<Project Sdk=\"Microsoft.NET.Sdk\">"
              "  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>"
              sprintf "  <ItemGroup><Compile Include=\"%s\" /></ItemGroup>" compileFile
              "</Project>" ]

    File.WriteAllText(firstProject, projectContents "First.fs")
    File.WriteAllText(secondProject, projectContents "Second.fs")
    File.WriteAllText(firstSource, "module First\nlet first value = if value then 1 else 0")
    File.WriteAllText(secondSource, "module Second\nlet second value = match value with | true -> 1 | _ -> 0")
    File.WriteAllText(
        solution,
        """
Microsoft Visual Studio Solution File, Format Version 12.00
# Visual Studio Version 17
VisualStudioVersion = 17.0.31903.59
MinimumVisualStudioVersion = 10.0.40219.1
Project("{F2A71F9B-5D33-465A-A702-920D77279786}") = "First", "First.fsproj", "{11111111-1111-1111-1111-111111111111}"
EndProject
Project("{F2A71F9B-5D33-465A-A702-920D77279786}") = "Second", "Second.fsproj", "{22222222-2222-2222-2222-222222222222}"
EndProject
Global
EndGlobal
"""
    )

    try
        let report = Program.analyzeSolution solution |> Async.RunSynchronously

        Assert.Equal<string list>([ "first"; "second" ], report.Bindings |> List.map (fun binding -> binding.Name))
        Assert.Empty report.Diagnostics
    finally
        Directory.Delete(solutionDirectory, true)

