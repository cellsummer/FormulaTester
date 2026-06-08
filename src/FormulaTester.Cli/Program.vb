Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports FormulaTester.Analysis
Imports FormulaTester.Codegen
Imports FormulaTester.Database
Imports FormulaTester.Compilation
Imports FormulaTester.Config
Imports FormulaTester.Manifest
Imports FormulaTester.Reporting
Imports FormulaTester.Running

Module Program

    ' Parsed manifests cached by absolute path so a suite/folder run reads each manifest once.
    Private ReadOnly _manifestCache As New Dictionary(Of String, ApiManifest)(StringComparer.OrdinalIgnoreCase)

    Function Main(args As String()) As Integer
        Try
            If args.Length = 0 Then
                PrintUsage()
                Return ExitCodes.Error
            End If

            Select Case args(0).ToLowerInvariant()
                Case "run"
                    Return RunCommand(args.Skip(1).ToArray())
                Case "analyze"
                    Return AnalyzeCommand(args.Skip(1).ToArray())
                Case "export"
                    Return ExportDbCommand(args.Skip(1).ToArray())
                Case "commit"
                    Return CommitDbCommand(args.Skip(1).ToArray())
                Case "scaffold"
                    Return ScaffoldCommand(args.Skip(1).ToArray())
                Case "-h", "--help", "help"
                    PrintUsage()
                    Return ExitCodes.Ok
                Case Else
                    Console.Error.WriteLine($"Unknown command '{args(0)}'.")
                    PrintUsage()
                    Return ExitCodes.Error
            End Select
        Catch ex As FileNotFoundException
            Console.Error.WriteLine($"error: file not found: {ex.FileName}")
            Return ExitCodes.Error
        Catch ex As Exception
            Console.Error.WriteLine($"error: {ex.Message}")
            Return ExitCodes.Error
        End Try
    End Function

    Private Function RunCommand(args As String()) As Integer
        Dim opts = ParseOptions(args)

        ' Collection modes take precedence when present.
        If opts.Value("suite") IsNot Nothing Then Return RunSuite(opts)
        If opts.Value("dir") IsNot Nothing Then Return RunDir(opts)

        Dim configPath = opts.Value("config")
        Dim cfg As TestConfig
        Dim configDir As String = Nothing
        If configPath IsNot Nothing Then
            configPath = Path.GetFullPath(configPath)
            cfg = ConfigReader.FromFile(configPath)
            configDir = Path.GetDirectoryName(configPath)
        Else
            cfg = New TestConfig()
        End If

        ' CLI flags override config paths. Config-relative paths resolve against the config dir.
        Dim formulaPath = ResolvePath(opts.Value("formula"), cfg.FormulaPath, configDir)
        Dim manifestPath = ResolvePath(opts.Value("manifest"), cfg.ManifestPath, configDir)

        If formulaPath Is Nothing Then
            Console.Error.WriteLine("error: no formula specified (use --formula or set ""formula"" in the config).")
            Return ExitCodes.Error
        End If
        If manifestPath Is Nothing Then
            Console.Error.WriteLine("error: no manifest specified (use --manifest or set ""manifest"" in the config).")
            Return ExitCodes.Error
        End If
        If Not File.Exists(formulaPath) Then Throw New FileNotFoundException(Nothing, formulaPath)
        If Not File.Exists(manifestPath) Then Throw New FileNotFoundException(Nothing, manifestPath)

        Dim manifest = CsvManifestReader.FromFile(manifestPath)
        Dim formulaCode = File.ReadAllText(formulaPath)
        Dim harness = HarnessGenerator.Generate(manifest, formulaCode, cfg)

        If opts.Flag("show-source") Then
            PrintNumberedSource(harness)
            Console.WriteLine()
        End If

        ' Machine-readable single-run result for the orchestrator.
        If opts.Flag("json") Then
            Dim jsonResult = TestPipeline.Execute(Path.GetFileName(formulaPath), manifest, formulaCode, cfg)
            Console.WriteLine(JsonReporter.Render(jsonResult))
            Return ExitFor(jsonResult.Status)
        End If

        Dim compiled = VbCompiler.Compile(harness)

        ' Show compile warnings (non-fatal).
        For Each d In compiled.Diagnostics.Where(Function(x) x.Severity = Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            Console.WriteLine($"warning: {d}")
        Next

        If Not compiled.Success Then
            Console.Error.WriteLine("Compilation failed:")
            For Each d In compiled.Errors
                Console.Error.WriteLine("  " & d.ToString())
            Next
            Return ExitCodes.Error
        End If

        Dim run = FormulaRunner.Run(compiled.Assembly, harness, manifest, cfg)
        Return ResultReporter.Report(manifest, cfg, run)
    End Function

    ''' <summary>Runs a suite file: shared defaults + a list of named, merged test cases.</summary>
    Private Function RunSuite(opts As ParsedOptions) As Integer
        Dim suitePath = Path.GetFullPath(opts.Value("suite"))
        If Not File.Exists(suitePath) Then Throw New FileNotFoundException(Nothing, suitePath)
        Dim baseDir = Path.GetDirectoryName(suitePath)

        Dim suite = SuiteReader.FromFile(suitePath)
        Dim cliManifest = opts.Value("manifest")

        Dim results As New List(Of CaseResult)
        For Each c In suite.Cases
            ' Manifest precedence: CLI flag > case/defaults manifest > suite-level manifest.
            Dim defaultManifest = If(c.Config.ManifestPath, suite.ManifestPath)
            results.Add(ExecuteCase(c.Name, c.Config, baseDir, cliManifest, opts.Value("formula"), defaultManifest))
        Next

        If results.Count = 0 Then
            Console.WriteLine("Suite contains no tests.")
            Return ExitCodes.Ok
        End If
        Return SuiteReporter.Report(results)
    End Function

    ''' <summary>Runs every *.test.json in a folder as a standalone case.</summary>
    Private Function RunDir(opts As ParsedOptions) As Integer
        Dim dirPath = Path.GetFullPath(opts.Value("dir"))
        If Not Directory.Exists(dirPath) Then Throw New DirectoryNotFoundException(dirPath)

        Dim files = Directory.GetFiles(dirPath, "*.test.json", SearchOption.TopDirectoryOnly).
            OrderBy(Function(f) f, StringComparer.OrdinalIgnoreCase).ToArray()

        If files.Length = 0 Then
            Console.WriteLine($"No *.test.json files found in {dirPath}.")
            Return ExitCodes.Ok
        End If

        Dim cliManifest = opts.Value("manifest")
        Dim results As New List(Of CaseResult)
        For Each file In files
            Dim name = Path.GetFileName(file)
            Try
                Dim cfg = ConfigReader.FromFile(file)
                results.Add(ExecuteCase(name, cfg, Path.GetDirectoryName(file), cliManifest, opts.Value("formula"), Nothing))
            Catch ex As Exception
                results.Add(ErrorCase(name, ex.Message))
            End Try
        Next

        Return SuiteReporter.Report(results)
    End Function

    ''' <summary>Resolves paths for one case, loads inputs, and runs it; setup problems become error cases.</summary>
    Private Function ExecuteCase(name As String, cfg As TestConfig, baseDir As String,
                                 cliManifest As String, cliFormula As String, defaultManifest As String) As CaseResult
        Try
            Dim formulaPath = ResolvePath(cliFormula, cfg.FormulaPath, baseDir)
            Dim manifestPath = ResolvePath(cliManifest, If(cfg.ManifestPath, defaultManifest), baseDir)

            If formulaPath Is Nothing Then Return ErrorCase(name, "no formula specified (set ""formula"").")
            If manifestPath Is Nothing Then Return ErrorCase(name, "no manifest specified (set ""manifest"" or use --manifest).")
            If Not File.Exists(formulaPath) Then Return ErrorCase(name, $"formula not found: {formulaPath}")
            If Not File.Exists(manifestPath) Then Return ErrorCase(name, $"manifest not found: {manifestPath}")

            Dim manifest = GetManifest(manifestPath)
            Dim formulaCode = File.ReadAllText(formulaPath)
            Return TestPipeline.Execute(name, manifest, formulaCode, cfg)
        Catch ex As Exception
            Return ErrorCase(name, ex.Message)
        End Try
    End Function

    Private Function GetManifest(manifestPath As String) As ApiManifest
        Dim cached As ApiManifest = Nothing
        If _manifestCache.TryGetValue(manifestPath, cached) Then Return cached
        cached = CsvManifestReader.FromFile(manifestPath)
        _manifestCache(manifestPath) = cached
        Return cached
    End Function

    ''' <summary>A case that failed during setup (missing file, no manifest, parse error).</summary>
    Private Function ErrorCase(name As String, message As String) As CaseResult
        Return New CaseResult With {
            .Name = name,
            .Status = CaseStatus.RuntimeError,
            .RuntimeError = message,
            .RuntimeFormulaLine = 0
        }
    End Function

    ''' <summary>Static analysis: which manifest members a formula references, plus unknown identifiers.</summary>
    Private Function AnalyzeCommand(args As String()) As Integer
        Dim opts = ParseOptions(args)

        Dim cfg As TestConfig
        Dim configDir As String = Nothing
        Dim configPath = opts.Value("config")
        If configPath IsNot Nothing Then
            configPath = Path.GetFullPath(configPath)
            cfg = ConfigReader.FromFile(configPath)
            configDir = Path.GetDirectoryName(configPath)
        Else
            cfg = New TestConfig()
        End If

        Dim formulaPath = ResolvePath(opts.Value("formula"), cfg.FormulaPath, configDir)
        Dim manifestPath = ResolvePath(opts.Value("manifest"), cfg.ManifestPath, configDir)
        If formulaPath Is Nothing Then
            Console.Error.WriteLine("error: no formula specified (use --formula).")
            Return ExitCodes.Error
        End If
        If manifestPath Is Nothing Then
            Console.Error.WriteLine("error: no manifest specified (use --manifest).")
            Return ExitCodes.Error
        End If
        If Not File.Exists(formulaPath) Then Throw New FileNotFoundException(Nothing, formulaPath)
        If Not File.Exists(manifestPath) Then Throw New FileNotFoundException(Nothing, manifestPath)

        Dim manifest = CsvManifestReader.FromFile(manifestPath)
        Dim formulaCode = File.ReadAllText(formulaPath)
        Dim report = ReferenceAnalyzer.Analyze(manifest, formulaCode, cfg)

        If opts.Flag("json") Then
            Console.WriteLine(JsonReporter.Render(report))
        Else
            Console.WriteLine($"Referenced inputs:    {Join(report.Inputs)}")
            Console.WriteLine($"Referenced outputs:   {Join(report.Outputs)}")
            Console.WriteLine($"Referenced functions: {Join(report.Functions)}")
            Console.WriteLine($"Referenced triggers:  {Join(report.Subs)}")
            If report.Unknown.Count > 0 Then
                Console.WriteLine($"Unknown identifiers:  {Join(report.Unknown)}")
            End If
        End If
        Return ExitCodes.Ok
    End Function

    Private Function Join(items As List(Of String)) As String
        If items.Count = 0 Then Return "(none)"
        Return String.Join(", ", items)
    End Function

    Private Function ExitFor(status As CaseStatus) As Integer
        Select Case status
            Case CaseStatus.Passed : Return ExitCodes.Ok
            Case CaseStatus.AssertionFailed : Return ExitCodes.AssertionFailed
            Case Else : Return ExitCodes.Error
        End Select
    End Function

    Private Const DefaultTable As String = "TABLES"
    Private Const DefaultScriptColumn As String = "FORMULA"

    ''' <summary>Reads formula rows from the Access DB and emits them as FormulaRecord JSON.</summary>
    Private Function ExportDbCommand(args As String()) As Integer
        Dim opts = ParseOptions(args)
        Dim db = opts.Value("db")
        If db Is Nothing Then
            Console.Error.WriteLine("error: export requires --db <path-to-.accdb>.")
            Return ExitCodes.Error
        End If
        db = Path.GetFullPath(db)

        Dim table = If(opts.Value("table"), DefaultTable)
        Dim scriptColumn = If(opts.Value("column"), If(opts.Value("script-column"), DefaultScriptColumn))
        Dim idColumn = If(opts.Value("id-column"), opts.Value("id"))
        Dim nameColumn = opts.Value("name-column")
        Dim metaColumns = SplitList(opts.Value("meta-columns"))

        Dim rows = AccessFormulaStore.Export(db, table, scriptColumn, idColumn, nameColumn, metaColumns)

        Dim formulas As New JsonArray()
        For Each r In rows
            Dim meta As New JsonObject()
            For Each kv In r.Metadata : meta(kv.Key) = kv.Value : Next
            formulas.Add(New JsonObject From {
                {"id", r.Id},
                {"name", r.Name},
                {"script", r.Script},
                {"inputs", New JsonArray()},
                {"outputs", New JsonArray()},
                {"metadata", meta}
            })
        Next
        Dim root As New JsonObject From {{"formulas", formulas}}
        Dim json = root.ToJsonString(New JsonSerializerOptions With {.WriteIndented = True})

        Dim outPath = opts.Value("out")
        If outPath Is Nothing Then
            Console.WriteLine(json)
        Else
            File.WriteAllText(Path.GetFullPath(outPath), json)
            Console.WriteLine($"Exported {rows.Count} formula(s) to {outPath}")
        End If
        Return ExitCodes.Ok
    End Function

    ''' <summary>Writes one edited formula back to the Access DB (backup-first, transactional).</summary>
    Private Function CommitDbCommand(args As String()) As Integer
        Dim opts = ParseOptions(args)
        Dim db = opts.Value("db")
        Dim id = opts.Value("id")
        Dim formula = opts.Value("formula")
        If db Is Nothing OrElse id Is Nothing OrElse formula Is Nothing Then
            Console.Error.WriteLine("error: commit requires --db <.accdb> --id <value> --formula <file>.")
            Return ExitCodes.Error
        End If
        db = Path.GetFullPath(db)
        formula = Path.GetFullPath(formula)
        If Not File.Exists(formula) Then Throw New FileNotFoundException(Nothing, formula)

        Dim table = If(opts.Value("table"), DefaultTable)
        Dim scriptColumn = If(opts.Value("column"), If(opts.Value("script-column"), DefaultScriptColumn))
        Dim idColumn = opts.Value("id-column")
        If String.IsNullOrEmpty(idColumn) Then idColumn = AccessFormulaStore.GetPrimaryKey(db, table)

        Dim script = File.ReadAllText(formula)
        Dim backup = Not opts.Flag("no-backup")

        Dim affected = AccessFormulaStore.Commit(db, table, scriptColumn, idColumn, id, script, backup)
        Console.WriteLine($"Committed {affected} row(s) to [{table}].[{scriptColumn}] where [{idColumn}] = {id}" &
                          If(backup, " (backup created)", ""))
        Return ExitCodes.Ok
    End Function

    Private Function SplitList(value As String) As List(Of String)
        Dim result As New List(Of String)
        If String.IsNullOrWhiteSpace(value) Then Return result
        For Each part In value.Split(","c)
            Dim p = part.Trim()
            If p.Length > 0 Then result.Add(p)
        Next
        Return result
    End Function

    Private Function ScaffoldCommand(args As String()) As Integer
        Dim opts = ParseOptions(args)
        Dim manifestPath = opts.Value("manifest")
        If manifestPath Is Nothing Then
            Console.Error.WriteLine("error: scaffold requires --manifest <path>.")
            Return ExitCodes.Error
        End If
        manifestPath = Path.GetFullPath(manifestPath)
        If Not File.Exists(manifestPath) Then Throw New FileNotFoundException(Nothing, manifestPath)

        Dim manifest = CsvManifestReader.FromFile(manifestPath)
        Dim formulaPath = opts.Value("formula")

        Dim root As New JsonObject()
        If formulaPath IsNot Nothing Then root("formula") = formulaPath
        root("manifest") = manifestPath

        Dim inputs As New JsonObject()
        For Each m In manifest.Inputs()
            inputs(m.Name) = DefaultJson(m.TypeName)
        Next
        root("inputs") = inputs

        Dim funcs As New JsonObject()
        For Each m In manifest.Functions()
            Dim arr As New JsonArray()
            arr.Add(DefaultJson(m.TypeName))
            funcs(m.Name) = arr
        Next
        root("functions") = funcs

        Dim expect As New JsonObject()
        For Each m In manifest.Outputs()
            expect(m.Name) = DefaultJson(m.TypeName)
        Next
        root("expect") = expect

        Dim json = root.ToJsonString(New JsonSerializerOptions With {.WriteIndented = True})

        Dim outPath = opts.Value("out")
        If outPath Is Nothing Then
            Console.WriteLine(json)
        Else
            File.WriteAllText(Path.GetFullPath(outPath), json)
            Console.WriteLine($"Wrote stub config to {outPath}")
        End If
        Return ExitCodes.Ok
    End Function

    Private Function DefaultJson(vbTypeName As String) As JsonNode
        Dim t = Common.VbTypes.Resolve(vbTypeName)
        If t Is GetType(Boolean) Then Return JsonValue.Create(False)
        If t Is GetType(String) Then Return JsonValue.Create("")
        If t Is GetType(Char) Then Return JsonValue.Create("")
        If t Is GetType(DateTime) Then Return JsonValue.Create("")
        If t.IsValueType Then Return JsonValue.Create(0)  ' numeric defaults
        Return JsonValue.Create(CType(Nothing, String))
    End Function

    ''' <summary>Resolves a path: CLI flag wins; otherwise the config value resolved against the config dir.</summary>
    Private Function ResolvePath(cliValue As String, configValue As String, configDir As String) As String
        If cliValue IsNot Nothing Then Return Path.GetFullPath(cliValue)
        If String.IsNullOrEmpty(configValue) Then Return Nothing
        If Path.IsPathRooted(configValue) Then Return configValue
        If configDir IsNot Nothing Then Return Path.GetFullPath(Path.Combine(configDir, configValue))
        Return Path.GetFullPath(configValue)
    End Function

    Private Sub PrintNumberedSource(harness As GeneratedHarness)
        Console.WriteLine("--- generated harness ---")
        Dim ln As Integer = 0
        For Each line In harness.Source.Replace(vbCrLf, vbLf).Split(ChrW(10))
            ln += 1
            Dim marker = If(ln >= harness.FormulaStartLine AndAlso
                            ln <= harness.FormulaStartLine + harness.FormulaLineCount - 1, ">", " ")
            Console.WriteLine($"{ln,4}{marker}{line}")
        Next
        Console.WriteLine("-------------------------")
    End Sub

    ''' <summary>Parses "--name value" options and "--flag" booleans.</summary>
    Private Function ParseOptions(args As String()) As ParsedOptions
        Dim result As New ParsedOptions()
        Dim i As Integer = 0
        While i < args.Length
            Dim a = args(i)
            If a.StartsWith("--") Then
                Dim name = a.Substring(2).ToLowerInvariant()
                If i + 1 < args.Length AndAlso Not args(i + 1).StartsWith("--") Then
                    result.Values(name) = args(i + 1)
                    i += 2
                Else
                    result.Flags.Add(name)
                    i += 1
                End If
            Else
                i += 1
            End If
        End While
        Return result
    End Function

    Private Sub PrintUsage()
        Console.WriteLine("formulatest - test VB.NET formula code without running the host app")
        Console.WriteLine()
        Console.WriteLine("Usage:")
        Console.WriteLine("  formulatest run --config <test.json> [--formula <f.vbfx>] [--manifest <api.csv>] [--show-source]")
        Console.WriteLine("  formulatest run --formula <f.vbfx> --manifest <api.csv>")
        Console.WriteLine("  formulatest run --suite <suite.json> [--manifest <api.csv>]")
        Console.WriteLine("  formulatest run --dir <folder> [--manifest <api.csv>]   (runs every *.test.json)")
        Console.WriteLine("  formulatest run ... --json                               (machine-readable result)")
        Console.WriteLine("  formulatest analyze --formula <f.vbfx> --manifest <api.csv> [--json]")
        Console.WriteLine("  formulatest export --db <app.accdb> [--table TABLES] [--column FORMULA] [--id-column <c>] [--name-column <c>] [--meta-columns a,b] [--out <records.json>]")
        Console.WriteLine("  formulatest commit --db <app.accdb> --id <value> --formula <f.vbfx> [--table TABLES] [--column FORMULA] [--id-column <c>] [--no-backup]")
        Console.WriteLine("  formulatest scaffold --manifest <api.csv> [--formula <f.vbfx>] [--out <test.json>]")
        Console.WriteLine()
        Console.WriteLine("Exit codes: 0 = ok/pass, 1 = error (bad args/compile/runtime), 2 = expectation failed")
    End Sub

    Private NotInheritable Class ParsedOptions
        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Public ReadOnly Flags As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        Public Function Value(name As String) As String
            Dim v As String = Nothing
            Values.TryGetValue(name, v)
            Return v
        End Function

        Public Function Flag(name As String) As Boolean
            Return Flags.Contains(name)
        End Function
    End Class

End Module
