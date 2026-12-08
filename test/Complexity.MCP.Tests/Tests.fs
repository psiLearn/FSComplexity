module Tests

open System
open System.IO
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
