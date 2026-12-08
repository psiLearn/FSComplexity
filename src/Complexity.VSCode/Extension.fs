module Extension

open System
open Fable.Core
open Fable.Core.JsInterop

type BindingScore =
    { name: string
      file: string
      startLine: int
      cyclomatic: int
      cognitive: int }

type AnalysisResult =
    { project: string
      bindings: BindingScore array
      skippedBindingLines: (string * int) array
      diagnostics: string array }

type ComplexityThresholds =
    { cyclomatic: int
      cognitive: int }

[<ImportAll("vscode")>]
let private vscode: obj = jsNative

[<Emit("$0.workspace.getConfiguration('fsharpComplexity').get($1, $2)")>]
let private setting (api: obj) (name: string) (fallback: obj): obj = jsNative

[<Emit("$0.extensionPath")>]
let private extensionPath (context: obj): string = jsNative

[<Emit("$0.workspace.findFiles('**/*.fsproj', '**/{bin,obj,node_modules}/**')")>]
let private findProjects (api: obj): JS.Promise<obj array> = jsNative

[<Emit("$0.fsPath")>]
let private uriPath (uri: obj): string = jsNative

[<Emit("$0.uri.fsPath")>]
let private documentPath (document: obj): string = jsNative

[<Emit("$0.getText()")>]
let private documentText (document: obj): string = jsNative

[<Emit("$0.toString()")>]
let private uriText (uri: obj): string = jsNative

[<Emit("$0.commands.registerCommand($1, $2)")>]
let private registerCommand (api: obj) (name: string) (callback: obj): obj = jsNative

[<Emit("$0.workspace.onDidSaveTextDocument($1)")>]
let private onDidSave (api: obj) (callback: obj): obj = jsNative

[<Emit("$0.subscriptions.push($1)")>]
let private subscribe (context: obj) (subscription: obj): unit = jsNative

[<Emit("$0.languages.createDiagnosticCollection('fsharp-complexity')")>]
let private createDiagnostics (api: obj): obj = jsNative

[<Emit("$0.clear()")>]
let private clearDiagnostics (collection: obj): unit = jsNative

[<Emit("$0.set($1, $2)")>]
let private setDiagnostics (collection: obj) (uri: obj) (items: obj array): unit = jsNative

[<Emit("$0.Uri.file($1)")>]
let private fileUri (api: obj) (path: string): obj = jsNative

[<Emit("new $0.Range($1, 0, $1, 0)")>]
let private diagnosticRange (api: obj) (line: int): obj = jsNative

[<Emit("new $0.Diagnostic($1, $2, $0.DiagnosticSeverity.Warning)")>]
let private warningDiagnostic (api: obj) (range: obj) (message: string): obj = jsNative

[<Emit("$0.source = 'F# Complexity'; $0.code = 'complexity-threshold';")>]
let private decorateDiagnostic (diagnostic: obj): unit = jsNative

[<Emit("$0.window.showErrorMessage($1)")>]
let private showError (api: obj) (message: string): unit = jsNative

[<Emit("$0.window.showInformationMessage($1)")>]
let private showInfo (api: obj) (message: string): unit = jsNative

[<Emit("$0.window.createOutputChannel('F# Complexity')")>]
let private createOutputChannel (api: obj): obj = jsNative

[<Emit("$0.appendLine($1)")>]
let private appendOutputLine (channel: obj) (message: string): unit = jsNative

[<Emit("$0.clear()")>]
let private clearOutputChannel (channel: obj): unit = jsNative

[<Emit("$0.show(true)")>]
let private showOutputChannel (channel: obj): unit = jsNative

[<Emit("$0.window.showQuickPick($1, {placeHolder: 'Select the F# project to analyze'})")>]
let private quickPick (api: obj) (items: obj array): JS.Promise<obj> = jsNative

[<Emit("({label: $0, description: $1, uri: $2})")>]
let private projectChoice (label: string) (description: string) (uri: obj): obj = jsNative

[<Emit("$0.uri")>]
let private choiceUri (choice: obj): obj = jsNative

[<Emit("$0.window.createWebviewPanel('fsharpComplexitySummary', 'F# Complexity Summary', $0.ViewColumn.Beside, {enableScripts: false})")>]
let private createSummaryPanel (api: obj): obj = jsNative

[<Emit("$0.onDidDispose($1)")>]
let private onPanelDisposed (panel: obj) (callback: obj): obj = jsNative

[<Emit("$0.webview.html = $1")>]
let private setPanelHtml (panel: obj) (html: string): unit = jsNative

[<Emit("$0.workspace.workspaceFolders?.[0]?.uri.fsPath || ''")>]
let private workspaceRoot (api: obj): string = jsNative

[<Import("resolve", "path")>]
let private resolvePath (root: string) (relative: string): string = jsNative

[<Import("existsSync", "fs")>]
let private fileExists (path: string): bool = jsNative

[<Import("execFile", "child_process")>]
let private execFile: obj = jsNative

[<Emit("new Promise((resolve, reject) => $0('dotnet', $1, {cwd: $2, windowsHide: true}, (error, stdout, stderr) => error ? reject(new Error(stderr || error.message)) : resolve(stdout)))")>]
let private runDotnet (exec: obj) (arguments: string array) (workingDirectory: string): JS.Promise<string> = jsNative

[<Emit("JSON.parse($0)")>]
let private parseResult (json: string): AnalysisResult = jsNative

[<Emit("setTimeout($0, $1)")>]
let private delay (callback: unit -> unit) (milliseconds: int): obj = jsNative

[<Emit("clearTimeout($0)")>]
let private cancelDelay (timer: obj): unit = jsNative

let private configuredProject root configured =
    let project = resolvePath root configured
    if fileExists project then Some(fileUri vscode project)
    else
        showError vscode (sprintf "Configured F# project not found: %s" project)
        None

let private discoverProject () = async {
    let! projects = findProjects vscode |> Async.AwaitPromise
    match projects with
    | [||] ->
        showError vscode "No .fsproj file found. Set fsharpComplexity.projectPath to select one."
        return None
    | [| project |] -> return Some project
    | many ->
        let choices = many |> Array.map (fun uri -> projectChoice (System.IO.Path.GetFileName(uriPath uri)) (uriPath uri) uri)
        let! choice = quickPick vscode choices |> Async.AwaitPromise
        return if isNull choice then None else Some(choiceUri choice)
}

let private selectProject () = async {
    let root = workspaceRoot vscode
    if String.IsNullOrWhiteSpace root then
        showInfo vscode "Open an F# workspace to analyze complexity."
        return None
    else
        let configured = setting vscode "projectPath" (box "") |> unbox<string>
        if String.IsNullOrWhiteSpace configured then return! discoverProject ()
        else return configuredProject root configured
}

let private analyzeProject extensionRoot projectPath sourceOverride = async {
    let bundledAnalyzer = System.IO.Path.Combine(extensionRoot, "server", "Complexity.dll")
    let sourceAnalyzer = System.IO.Path.GetFullPath(System.IO.Path.Combine(extensionRoot, "..", "Complexity", "Complexity.fsproj"))
    let arguments =
        if fileExists bundledAnalyzer then [| bundledAnalyzer; "--json"; projectPath |]
        elif fileExists sourceAnalyzer then [| "run"; "--project"; sourceAnalyzer; "--"; "--json"; projectPath |]
        else failwith "Analyzer runtime is missing. Build or reinstall the extension."

    let arguments =
        match sourceOverride with
        | Some(path, contents) -> Array.concat [ arguments; [| "--source-override"; path; contents |] ]
        | None -> arguments

    let! json = runDotnet execFile arguments (System.IO.Path.GetDirectoryName projectPath) |> Async.AwaitPromise
    return parseResult json
}

let private escapeHtml (value: string) =
    value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;")

let private renderSummary (result: AnalysisResult) (highComplexityCount: int) =
    let highest =
        result.bindings
        |> Array.sortByDescending (fun binding -> binding.cognitive)
        |> Array.tryHead

    let highestText =
        highest
        |> Option.map (fun binding -> sprintf "%s (%d)" (escapeHtml binding.name) binding.cognitive)
        |> Option.defaultValue "none"

    sprintf "<!doctype html><html><head><meta charset=\"UTF-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none';\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"></head><body><h1>F# Complexity</h1><p>Project: %s</p><p>Functions analyzed: %d</p><p>Above configured limits: %d</p><p>Highest cognitive complexity: %s</p></body></html>"
        (escapeHtml (System.IO.Path.GetFileName result.project))
        result.bindings.Length
        highComplexityCount
        highestText

let private configuredThresholds () =
    { cyclomatic = setting vscode "maxCyclomatic" (box 10) |> unbox<int>
      cognitive = setting vscode "maxCognitive" (box 15) |> unbox<int> }

let private warningForBinding thresholds (binding: BindingScore) =
    let reasons =
        [ if binding.cyclomatic > thresholds.cyclomatic then
              yield sprintf "cyclomatic %d > %d" binding.cyclomatic thresholds.cyclomatic
          if binding.cognitive > thresholds.cognitive then
              yield sprintf "cognitive %d > %d" binding.cognitive thresholds.cognitive ]

    match reasons with
    | [] -> None
    | values ->
        let uri = fileUri vscode binding.file
        let line = max 0 (binding.startLine - 1)
        let message = sprintf "%s: %s" binding.name (String.concat ", " values)
        let item = warningDiagnostic vscode (diagnosticRange vscode line) message
        decorateDiagnostic item
        Some(uri, item)

let private thresholdWarnings thresholds bindings =
    bindings |> Array.choose (warningForBinding thresholds)

let private publishWarnings (collection: obj) warnings =
    warnings
    |> Array.groupBy (fun (uri, _) -> uriText uri)
    |> Array.iter (fun (_, entries) ->
        let uri, _ = entries[0]
        setDiagnostics collection uri (entries |> Array.map snd))

let private updateSummary (context: obj) (summaryPanel: obj ref) showSummary result warningCount =
    if showSummary && isNull summaryPanel.Value then
        summaryPanel.Value <- createSummaryPanel vscode
        subscribe context summaryPanel.Value
        subscribe context (onPanelDisposed summaryPanel.Value (box (fun _ -> summaryPanel.Value <- null)))

    if not (isNull summaryPanel.Value) then
        setPanelHtml summaryPanel.Value (renderSummary result warningCount)

let private analyzeSelectedProject context collection summaryPanel showSummary output uri sourceOverride = async {
    clearDiagnostics collection
    clearOutputChannel output
    let projectPath = uriPath uri
    appendOutputLine output (sprintf "Analyzing F# project: %s" projectPath)
    let! result = analyzeProject (extensionPath context) projectPath sourceOverride
    let warnings = thresholdWarnings (configuredThresholds ()) result.bindings
    publishWarnings collection warnings
    updateSummary context summaryPanel showSummary result warnings.Length

    appendOutputLine output (sprintf "Analyzed %d function(s); %d exceeded configured thresholds." result.bindings.Length warnings.Length)

    if warnings.Length = 0 then
        appendOutputLine output "No complexity warnings. Lower fsharpComplexity.maxCyclomatic or fsharpComplexity.maxCognitive to see more findings."

    if result.skippedBindingLines.Length > 0 then
        appendOutputLine output (sprintf "Skipped %d unsupported binding pattern(s)." result.skippedBindingLines.Length)

    result.diagnostics |> Array.iter (appendOutputLine output)
}

let private runAnalysis (context: obj) (diagnostics: obj) (summaryPanel: obj ref) (output: obj) (showSummary: bool) sourceOverride = async {
    let! project = selectProject ()
    match project with
    | None -> return ()
    | Some uri ->
        try
            do! analyzeSelectedProject context diagnostics summaryPanel showSummary output uri sourceOverride
        with error ->
            clearDiagnostics diagnostics
            appendOutputLine output (sprintf "Analysis failed: %s" error.Message)
            showError vscode (sprintf "F# Complexity: %s" error.Message)
}

let activate (context: obj) =
    let diagnostics = createDiagnostics vscode
    let output = createOutputChannel vscode
    let summaryPanel = ref null
    subscribe context diagnostics
    subscribe context output
    let analyze = registerCommand vscode "complexity.analyzeProject" (box (fun _ -> showOutputChannel output; Async.StartAsPromise(runAnalysis context diagnostics summaryPanel output false None) |> box))
    let summary = registerCommand vscode "complexity.showSummary" (box (fun _ -> showOutputChannel output; Async.StartAsPromise(runAnalysis context diagnostics summaryPanel output true None) |> box))
    subscribe context analyze
    subscribe context summary

    let mutable timer: obj = null
    let onSave =
        onDidSave vscode (box (fun document ->
            if document?languageId = "fsharp" then
                if not (isNull timer) then cancelDelay timer
                let sourceOverride = Some(documentPath document, documentText document)
                timer <- delay (fun () -> Async.StartAsPromise(runAnalysis context diagnostics summaryPanel output false sourceOverride) |> ignore) 350))
    subscribe context onSave

let deactivate () = ()
