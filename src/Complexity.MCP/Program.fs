module Complexity.MCP

open System
open System.ComponentModel
open System.IO
open System.Text.Json
open System.Threading.Tasks
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging
open ModelContextProtocol
open ModelContextProtocol.Server

type WorkspaceScope(root: string) =
    member _.Root = root

module WorkspacePath =
    let private resolveLinks (path: string) =
        let fullPath = Path.GetFullPath path
        let pathRoot = Path.GetPathRoot fullPath
        let segments =
            fullPath.Substring(pathRoot.Length).Split(
                [| Path.DirectorySeparatorChar; Path.AltDirectorySeparatorChar |],
                StringSplitOptions.RemoveEmptyEntries
            )

        segments
        |> Array.fold (fun current segment ->
            let candidate = Path.Combine(current, segment)

            if Directory.Exists candidate then
                match DirectoryInfo(candidate).ResolveLinkTarget(true) with
                | null -> candidate
                | target -> target.FullName
            elif File.Exists candidate then
                match FileInfo(candidate).ResolveLinkTarget(true) with
                | null -> candidate
                | target -> target.FullName
            else
                candidate) pathRoot
        |> Path.GetFullPath

    let private staysWithin root candidate =
        let relativePath = Path.GetRelativePath(root, candidate)
        relativePath <> ".."
        && not (relativePath.StartsWith(".." + string Path.DirectorySeparatorChar, StringComparison.Ordinal))
        && not (Path.IsPathRooted relativePath)

    let resolveProjectPath (workspaceRoot: string) (projectPath: string) =
        if Path.IsPathRooted projectPath then
            Error "projectPath must be relative to the configured workspace root."
        else
            let canonicalRoot = resolveLinks workspaceRoot
            let candidate = Path.GetFullPath(Path.Combine(canonicalRoot, projectPath)) |> resolveLinks

            if not (staysWithin canonicalRoot candidate) then
                Error "projectPath must stay within the configured workspace root."
            elif not (String.Equals(Path.GetExtension(candidate), ".fsproj", StringComparison.OrdinalIgnoreCase)) then
                Error "projectPath must identify an .fsproj file."
            elif not (File.Exists candidate) then Error(sprintf "Project file was not found: %s" projectPath)
            else Ok candidate

let private serializeReport projectPath (report: Program.AnalysisReport) =
    let result =
        {| project = projectPath
           bindings = report.Bindings
           skippedBindingLines = report.SkippedBindingLines
           diagnostics = report.Diagnostics |> Array.map (fun diagnostic -> diagnostic.ToString()) |}

    let options = JsonSerializerOptions(PropertyNamingPolicy = JsonNamingPolicy.CamelCase)
    JsonSerializer.Serialize(result, options)

[<McpServerToolType>]
type ComplexityTools(workspace: WorkspaceScope) =
    [<McpServerTool>]
    [<Description("Analyze an F# project and return per-function cyclomatic and cognitive complexity scores, source locations, skipped bindings, and parser diagnostics as JSON.")>]
    member _.AnalyzeProject([<Description("Path to an .fsproj file relative to the configured workspace root.")>] projectPath: string) : Task<string> =
        task {
            match WorkspacePath.resolveProjectPath workspace.Root projectPath with
            | Error message -> return raise (McpException message)
            | Ok fullPath ->
                try
                    let! report = Program.analyzeProject fullPath |> Async.StartAsTask
                    return serializeReport fullPath report
                with
                | :? OperationCanceledException as error -> return raise error
                | error -> return raise (McpException(sprintf "Project analysis failed: %s" error.Message))
        }

let private workspaceRootArgument (args: string array) =
    match args |> Array.tryFindIndex ((=) "--workspace-root") with
    | Some index when index + 1 < args.Length -> Some args[index + 1]
    | _ -> None

[<EntryPoint>]
let main args =
    match workspaceRootArgument args with
    | None ->
        eprintfn "Usage: Complexity.MCP --workspace-root <directory>"
        2
    | Some root when not (Directory.Exists root) ->
        eprintfn "Workspace directory was not found: %s" root
        2
    | Some root ->
        let workspace = WorkspaceScope(Path.GetFullPath root)
        let builder = Host.CreateApplicationBuilder(Array.empty)
        builder.Logging.ClearProviders() |> ignore
        builder.Logging.AddConsole(fun options -> options.LogToStandardErrorThreshold <- LogLevel.Trace) |> ignore

        builder.Services.AddSingleton<WorkspaceScope>(workspace) |> ignore
        builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<ComplexityTools>() |> ignore

        builder.Build().RunAsync() |> Async.AwaitTask |> Async.RunSynchronously
        0
