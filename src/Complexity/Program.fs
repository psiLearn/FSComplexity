#nowarn "57"

open System
open System.IO
open System.Diagnostics
open System.Text.Json
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

type BindingScore =
    { Name: string
      File: string
      StartLine: int
      Cyclomatic: int
      Cognitive: int }

type AnalysisReport =
    { Bindings: BindingScore list
      SkippedBindingLines: (string * int) list
      Diagnostics: FSharp.Compiler.Diagnostics.FSharpDiagnostic array }

let checker = FSharpChecker.Create()

let rec patternName allowLongIdentifier (pattern: SynPat) =
    match pattern with
    | SynPat.Named(ident = SynIdent(ident = id)) -> Some id.idText
    | SynPat.LongIdent(longDotId = SynLongIdent(id = ids)) when allowLongIdentifier ->
        ids
        |> List.tryLast
        |> Option.bind (fun id ->
            let name = id.idText
            if not (String.IsNullOrEmpty name) && Char.IsLower name[0] then Some name else None)
    | SynPat.Typed(inner, _, _)
    | SynPat.Paren(inner, _)
    | SynPat.Attrib(inner, _, _) -> patternName allowLongIdentifier inner
    | _ -> None

let bindingName (pattern: SynPat) = patternName true pattern

let private branchDetails (expr: SynExpr) =
    match expr with
    | SynExpr.IfThenElse(_, thenBranch, elseBranch, _, _, _, _) ->
        1, thenBranch.Range :: (elseBranch |> Option.map (fun branch -> [ branch.Range ]) |> Option.defaultValue [])
    | SynExpr.Match(_, _, clauses, _, _)
    | SynExpr.MatchBang(_, _, clauses, _, _)
    | SynExpr.MatchLambda(_, _, clauses, _, _) ->
        max 0 (clauses.Length - 1), clauses |> List.map (fun (SynMatchClause(_, _, result, _, _, _)) -> result.Range)
    | SynExpr.For(_, _, _, _, _, _, _, body, _) -> 1, [ body.Range ]
    | SynExpr.ForEach(_, _, _, _, _, _, body, _) -> 1, [ body.Range ]
    | SynExpr.While(_, _, body, _) -> 1, [ body.Range ]
    | _ -> 0, []

let private decisionExpressions (expressions: SynExpr list) =
    expressions
    |> List.choose (fun expr ->
        let increment, _ = branchDetails expr
        if increment > 0 then Some(expr, increment) else None)

let private rangeContains (outer: range) (inner: range) =
    let start (sourceRange: range) = sourceRange.Start.Line, sourceRange.Start.Column
    let finish (sourceRange: range) = sourceRange.End.Line, sourceRange.End.Column
    start outer <= start inner && finish outer >= finish inner

let private expressionComplexity (bodyRange: range) (expressions: SynExpr list) =
    let branches =
        expressions
        |> List.filter (fun expr -> rangeContains bodyRange expr.Range)
        |> decisionExpressions

    let cyclomatic = branches |> List.sumBy snd

    let cognitive =
        branches
        |> List.sumBy (fun (expr, _) ->
            let nesting =
                branches
                |> List.sumBy (fun (candidate, _) ->
                    let _, bodyRanges = branchDetails candidate
                    if bodyRanges |> List.exists (fun bodyRange -> rangeContains bodyRange expr.Range) then 1 else 0)
            1 + nesting)

    cyclomatic, cognitive

let private analyzeSource (path: string) (sourceText: ISourceText) (parsingOptions: FSharpParsingOptions) = async {
    let! parsed = checker.ParseFile(path, sourceText, parsingOptions)
    let expressions =
        ParsedInput.fold
            (fun collected _ node ->
                match node with
                | SyntaxNode.SynExpr expression -> expression :: collected
                | _ -> collected)
            []
            parsed.ParseTree

    let bindings = ResizeArray<BindingScore>()
    let skippedBindingLines = ResizeArray<string * int>()
    let rec visitDeclarations declarations =
        for declaration in declarations do
            match declaration with
            | SynModuleDecl.Let(_, letBindings, _, _) ->
                for (SynBinding(_, _, _, _, _, _, _, headPattern, _, body, range, _, _)) in letBindings do
                    match bindingName headPattern with
                    | Some name ->
                        let cyclomatic, cognitive = expressionComplexity body.Range expressions
                        bindings.Add
                            { Name = name
                              File = path
                              StartLine = range.StartLine
                              Cyclomatic = cyclomatic + 1
                              Cognitive = cognitive }
                    | None -> skippedBindingLines.Add(path, range.StartLine)
            | SynModuleDecl.NestedModule(_, _, nestedDeclarations, _, _, _) ->
                visitDeclarations nestedDeclarations
            | SynModuleDecl.NamespaceFragment(SynModuleOrNamespace(_, _, _, nestedDeclarations, _, _, _, _, _)) ->
                visitDeclarations nestedDeclarations
            | _ -> ()

    match parsed.ParseTree with
    | ParsedInput.ImplFile(ParsedImplFileInput(contents = modules)) ->
        for SynModuleOrNamespace(_, _, _, declarations, _, _, _, _, _) in modules do
            visitDeclarations declarations
    | _ -> ()

    return
        { Bindings = List.ofSeq bindings
          SkippedBindingLines = List.ofSeq skippedBindingLines
          Diagnostics = parsed.Diagnostics }
}

let analyzeFile path = async {
    let! source = File.ReadAllTextAsync(path) |> Async.AwaitTask
    let sourceText = SourceText.ofString source
    let! options, _ = checker.GetProjectOptionsFromScript(path, sourceText)
    let parsingOptions, _ = checker.GetParsingOptionsFromProjectOptions(options)
    return! analyzeSource path sourceText parsingOptions
}

let private propertyText (properties: JsonElement) (propertyName: string) =
    match properties.TryGetProperty propertyName with
    | true, value when value.ValueKind = JsonValueKind.String -> value.GetString()
    | _ -> ""

let private evaluateProject projectPath = async {
    let startInfo = ProcessStartInfo("dotnet")
    startInfo.ArgumentList.Add("msbuild")
    startInfo.ArgumentList.Add(Path.GetFullPath projectPath)
    startInfo.ArgumentList.Add("-getItem:Compile")
    startInfo.ArgumentList.Add("-getProperty:DefineConstants,LangVersion,OtherFlags")
    startInfo.UseShellExecute <- false
    startInfo.RedirectStandardOutput <- true
    startInfo.RedirectStandardError <- true
    startInfo.CreateNoWindow <- true

    use msbuildProcess = new Process(StartInfo = startInfo)

    if not (msbuildProcess.Start()) then
        return raise (InvalidOperationException "Could not start dotnet msbuild.")

    let outputTask = msbuildProcess.StandardOutput.ReadToEndAsync()
    let errorTask = msbuildProcess.StandardError.ReadToEndAsync()
    do! msbuildProcess.WaitForExitAsync() |> Async.AwaitTask
    let! output = outputTask |> Async.AwaitTask
    let! error = errorTask |> Async.AwaitTask

    if msbuildProcess.ExitCode <> 0 then
        return raise (InvalidOperationException(sprintf "MSBuild could not evaluate '%s': %s" projectPath error))

    use document = JsonDocument.Parse output
    let root = document.RootElement
    let properties = root.GetProperty("Properties")
    let sourceFiles =
        root.GetProperty("Items").GetProperty("Compile").EnumerateArray()
        |> Seq.map (fun item -> item.GetProperty("FullPath").GetString())
        |> Seq.toList

    if List.isEmpty sourceFiles then
        return raise (InvalidOperationException(sprintf "No F# Compile items found in '%s'." projectPath))

    let defines =
        propertyText properties "DefineConstants"
        |> fun value -> value.Split(';', StringSplitOptions.RemoveEmptyEntries)
        |> Array.map (fun value -> "--define:" + value)

    let langVersion = propertyText properties "LangVersion"
    let langArgs = if String.IsNullOrWhiteSpace langVersion then [||] else [| "--langversion:" + langVersion |]
    let otherFlags =
        propertyText properties "OtherFlags"
        |> fun value -> value.Split(' ', StringSplitOptions.RemoveEmptyEntries)

    let parsingOptions, diagnostics =
        checker.GetParsingOptionsFromCommandLineArgs(sourceFiles, Array.concat [ langArgs; defines; otherFlags ] |> Array.toList)

    return sourceFiles, parsingOptions, diagnostics |> List.toArray
}

let analyzeProjectWithSourceOverride projectPath sourceOverride = async {
    let! sourceFiles, parsingOptions, projectDiagnostics = evaluateProject projectPath
    let mutable reports = []

    for sourceFile in sourceFiles do
        let! source =
            match sourceOverride with
            | Some(path, contents) when String.Equals(Path.GetFullPath sourceFile, Path.GetFullPath path, StringComparison.OrdinalIgnoreCase) ->
                async.Return contents
            | _ -> File.ReadAllTextAsync(sourceFile) |> Async.AwaitTask
        let! report = analyzeSource sourceFile (SourceText.ofString source) parsingOptions
        reports <- report :: reports

    let reports = List.rev reports
    return
        { Bindings = reports |> List.collect (fun report -> report.Bindings)
          SkippedBindingLines = reports |> List.collect (fun report -> report.SkippedBindingLines)
          Diagnostics = Array.append projectDiagnostics (reports |> List.collect (fun report -> List.ofArray report.Diagnostics) |> List.toArray) }
}

let analyzeProject projectPath = analyzeProjectWithSourceOverride projectPath None

let solutionProjects solutionPath = async {
    let solutionPath = Path.GetFullPath solutionPath
    let solutionDirectory = Path.GetDirectoryName solutionPath
    let startInfo = ProcessStartInfo("dotnet")
    startInfo.ArgumentList.Add("sln")
    startInfo.ArgumentList.Add(solutionPath)
    startInfo.ArgumentList.Add("list")
    startInfo.WorkingDirectory <- solutionDirectory
    startInfo.UseShellExecute <- false
    startInfo.RedirectStandardOutput <- true
    startInfo.RedirectStandardError <- true
    startInfo.CreateNoWindow <- true

    use slnProcess = new Process(StartInfo = startInfo)

    if not (slnProcess.Start()) then
        return raise (InvalidOperationException "Could not start dotnet sln.")

    let outputTask = slnProcess.StandardOutput.ReadToEndAsync()
    let errorTask = slnProcess.StandardError.ReadToEndAsync()
    do! slnProcess.WaitForExitAsync() |> Async.AwaitTask
    let! output = outputTask |> Async.AwaitTask
    let! error = errorTask |> Async.AwaitTask

    if slnProcess.ExitCode <> 0 then
        return raise (InvalidOperationException(sprintf "Could not read projects from '%s': %s" solutionPath error))

    let projects =
        output.Split([| '\r'; '\n' |], StringSplitOptions.RemoveEmptyEntries)
        |> Array.map (fun line -> line.Trim())
        |> Array.filter (fun line -> line.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase))
        |> Array.map (fun project -> Path.GetFullPath(Path.Combine(solutionDirectory, project)))
        |> Array.toList

    if List.isEmpty projects then
        return raise (InvalidOperationException(sprintf "No F# projects found in '%s'." solutionPath))

    return projects
}

let analyzeSolutionWithSourceOverride solutionPath sourceOverride = async {
    let! projects = solutionProjects solutionPath
    let mutable reports = []

    for project in projects do
        let! report = analyzeProjectWithSourceOverride project sourceOverride
        reports <- report :: reports

    let reports = List.rev reports
    return
        { Bindings = reports |> List.collect (fun report -> report.Bindings)
          SkippedBindingLines = reports |> List.collect (fun report -> report.SkippedBindingLines)
          Diagnostics = reports |> List.collect (fun report -> List.ofArray report.Diagnostics) |> List.toArray }
}

let analyzeSolution solutionPath = analyzeSolutionWithSourceOverride solutionPath None

let private isSupportedInput (path: string) =
    [ ".fs"; ".fsx"; ".fsproj"; ".sln" ]
    |> List.contains (Path.GetExtension(path).ToLowerInvariant())

let private analyzePath (path: string) sourceOverride =
    match Path.GetExtension(path).ToLowerInvariant() with
    | ".fsproj" ->
        analyzeProjectWithSourceOverride path sourceOverride |> Async.RunSynchronously
    | ".sln" -> analyzeSolutionWithSourceOverride path sourceOverride |> Async.RunSynchronously
    | _ ->
        analyzeFile path |> Async.RunSynchronously

let private parseArguments (args: string array) =
    let rec loop (remaining: string list) (jsonOutput: bool) (sourceOverride: (string * string) option) (inputPath: string option) =
        match remaining with
        | [] -> jsonOutput, sourceOverride, inputPath
        | "--json" :: tail -> loop tail true sourceOverride inputPath
        | "--source-override" :: path :: contents :: tail -> loop tail jsonOutput (Some(path, contents)) inputPath
        | value :: tail when inputPath.IsNone -> loop tail jsonOutput sourceOverride (Some value)
        | _ :: tail -> loop tail jsonOutput sourceOverride inputPath

    loop (List.ofArray args) false None None

let private printJsonReport path report =
    let result =
        {| project = Path.GetFullPath path
           bindings = report.Bindings
           skippedBindingLines = report.SkippedBindingLines
           diagnostics = report.Diagnostics |> Array.map (fun diagnostic -> diagnostic.ToString()) |}
    let jsonOptions = JsonSerializerOptions(PropertyNamingPolicy = JsonNamingPolicy.CamelCase)
    printfn "%s" (JsonSerializer.Serialize(result, jsonOptions))

let private printTextReport path report =
    for diagnostic in report.Diagnostics do
        eprintfn "%s" (diagnostic.ToString())

    printfn "F# Complexity Analyzer (initial syntax-based estimates)"
    printfn "%s" (Path.GetFullPath path)
    printfn "%-35s %-30s %6s %10s %10s" "Binding" "File" "Line" "Cyclomatic" "Cognitive"
    printfn "%s" (String('-', 100))

    for binding in report.Bindings do
        printfn "%-35s %-30s %6d %10d %10d" binding.Name (Path.GetFileName(binding.File)) binding.StartLine binding.Cyclomatic binding.Cognitive

    printfn "\nAnalyzed %d named binding(s)." report.Bindings.Length

    if not (List.isEmpty report.SkippedBindingLines) then
        let lines = report.SkippedBindingLines |> List.map (fun (_, line) -> string line) |> String.concat ", "
        eprintfn "Skipped %d binding(s) with unsupported patterns on line(s): %s." report.SkippedBindingLines.Length lines

let private hasErrors report =
    report.Diagnostics
    |> Array.exists (fun diagnostic -> diagnostic.Severity = FSharp.Compiler.Diagnostics.FSharpDiagnosticSeverity.Error)

let private runAnalysis path jsonOutput sourceOverride =
    try
        let report = analyzePath path sourceOverride
        if jsonOutput then printJsonReport path report else printTextReport path report
        if hasErrors report && not jsonOutput then 1 else 0
    with
    | :? IOException as error ->
        eprintfn "Could not read '%s': %s" path error.Message
        2
    | :? UnauthorizedAccessException as error ->
        eprintfn "Could not access '%s': %s" path error.Message
        2
    | :? InvalidOperationException as error ->
        eprintfn "%s" error.Message
        2

[<EntryPoint>]
let main args =
    let jsonOutput, sourceOverride, inputPath = parseArguments args

    match inputPath with
    | None ->
        eprintfn "Usage: dotnet run -- [--json] <file.fs|file.fsx|project.fsproj|solution.sln>"
        2
    | Some path when not (File.Exists path) ->
        eprintfn "Source file '%s' was not found." path
        2
    | Some path when not (isSupportedInput path) ->
        eprintfn "Expected a .fs, .fsx, .fsproj, or .sln file, got '%s'." path
        2
    | Some path -> runAnalysis path jsonOutput sourceOverride
