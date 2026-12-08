module Tests

open System
open System.IO
open System.Text.Json
open Complexity.MCP
open ModelContextProtocol
open Xunit

let private withTemporaryDirectory action =
    let path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory path |> ignore

    try action path
    finally Directory.Delete(path, true)

[<Fact>]
let ``accepts a project inside the workspace`` () =
    withTemporaryDirectory (fun workspace ->
        let projectPath = Path.Combine(workspace, "src", "App.fsproj")
        Directory.CreateDirectory(Path.GetDirectoryName projectPath) |> ignore
        File.WriteAllText(projectPath, "<Project />")

        let result = WorkspacePath.resolveProjectPath workspace "src/App.fsproj"

        Assert.Equal(Ok(Path.GetFullPath projectPath), result))

[<Fact>]
let ``rejects parent traversal`` () =
    withTemporaryDirectory (fun workspace ->
        let result = WorkspacePath.resolveProjectPath workspace "../outside.fsproj"

        match result with
        | Error message -> Assert.Contains("within", message)
        | Ok path -> failwithf "Expected path rejection, received %s" path)

[<Fact>]
let ``reports invalid input as an MCP error`` () =
    withTemporaryDirectory (fun workspace ->
        let tools = ComplexityTools(WorkspaceScope workspace)

        let error =
            Assert.ThrowsAsync<McpException>(fun () -> tools.AnalyzeProject("../outside.fsproj"))
            |> Async.AwaitTask
            |> Async.RunSynchronously

        Assert.Contains("within", error.Message))

[<Fact>]
let ``reports analyzer failures as MCP errors`` () =
    withTemporaryDirectory (fun workspace ->
        File.WriteAllText(Path.Combine(workspace, "Broken.fsproj"), "<Project><broken>")
        let tools = ComplexityTools(WorkspaceScope workspace)

        let error =
            Assert.ThrowsAsync<McpException>(fun () -> tools.AnalyzeProject("Broken.fsproj"))
            |> Async.AwaitTask
            |> Async.RunSynchronously

        Assert.Contains("Project analysis failed", error.Message))

[<Fact>]
let ``analyzes a solution through the MCP tool`` () =
    withTemporaryDirectory (fun workspace ->
        File.WriteAllText(
            Path.Combine(workspace, "Sample.fsproj"),
            """
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><Compile Include="Source.fs" /></ItemGroup>
</Project>
"""
        )
        File.WriteAllText(Path.Combine(workspace, "Source.fs"), "module Sample\nlet classify value = if value then 1 else 0")
        File.WriteAllText(
            Path.Combine(workspace, "Sample.sln"),
            """
Microsoft Visual Studio Solution File, Format Version 12.00
# Visual Studio Version 17
VisualStudioVersion = 17.0.31903.59
MinimumVisualStudioVersion = 10.0.40219.1
Project("{F2A71F9B-5D33-465A-A702-920D77279786}") = "Sample", "Sample.fsproj", "{44444444-4444-4444-4444-444444444444}"
EndProject
Global
EndGlobal
"""
        )
        let tools = ComplexityTools(WorkspaceScope workspace)
        let json = tools.AnalyzeProject("Sample.sln").GetAwaiter().GetResult()
        use report = JsonDocument.Parse json
        let bindingName = report.RootElement.GetProperty("bindings").[0].GetProperty("name").GetString()

        Assert.Equal("classify", bindingName))

[<Fact>]
let ``rejects a project reached through an outside directory symlink`` () =
    withTemporaryDirectory (fun temporaryRoot ->
        let workspace = Path.Combine(temporaryRoot, "workspace")
        let outside = Path.Combine(temporaryRoot, "outside")
        Directory.CreateDirectory workspace |> ignore
        Directory.CreateDirectory outside |> ignore

        let outsideProject = Path.Combine(outside, "External.fsproj")
        File.WriteAllText(outsideProject, "<Project />")

        let link = Path.Combine(workspace, "linked")
        Directory.CreateSymbolicLink(link, outside) |> ignore

        let result = WorkspacePath.resolveProjectPath workspace "linked/External.fsproj"

        match result with
        | Error message -> Assert.Contains("within", message)
        | Ok path -> failwithf "Expected symlink path rejection, received %s" path)

[<Fact>]
let ``rejects solutions that reference projects outside the workspace`` () =
    withTemporaryDirectory (fun temporaryRoot ->
        let workspace = Path.Combine(temporaryRoot, "workspace")
        let outside = Path.Combine(temporaryRoot, "outside")
        Directory.CreateDirectory workspace |> ignore
        Directory.CreateDirectory outside |> ignore
        File.WriteAllText(Path.Combine(outside, "External.fsproj"), "<Project />")

        let solution = Path.Combine(workspace, "Sample.sln")
        File.WriteAllText(
            solution,
            """
Microsoft Visual Studio Solution File, Format Version 12.00
# Visual Studio Version 17
VisualStudioVersion = 17.0.31903.59
MinimumVisualStudioVersion = 10.0.40219.1
Project("{F2A71F9B-5D33-465A-A702-920D77279786}") = "External", "../outside/External.fsproj", "{33333333-3333-3333-3333-333333333333}"
EndProject
Global
EndGlobal
"""
        )
        let tools = ComplexityTools(WorkspaceScope workspace)

        let error =
            Assert.ThrowsAsync<McpException>(fun () -> tools.AnalyzeProject("Sample.sln"))
            |> Async.AwaitTask
            |> Async.RunSynchronously

        Assert.Contains("within", error.Message))
