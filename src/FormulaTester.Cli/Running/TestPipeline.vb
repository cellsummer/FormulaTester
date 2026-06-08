Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.CodeAnalysis
Imports FormulaTester.Codegen
Imports FormulaTester.Compilation
Imports FormulaTester.Config
Imports FormulaTester.Manifest
Imports FormulaTester.Reporting

Namespace Running

    Public Enum CaseStatus
        Passed
        AssertionFailed
        CompileError
        RuntimeError
    End Enum

    ''' <summary>The structured outcome of running one formula case end-to-end.</summary>
    Public NotInheritable Class CaseResult
        Public Property Name As String
        Public Property Status As CaseStatus
        Public Property CompileWarnings As New List(Of MappedDiagnostic)
        Public Property CompileErrors As New List(Of MappedDiagnostic)
        Public Property RuntimeError As String
        Public Property RuntimeFormulaLine As Integer
        ''' <summary>Per-output evaluation (populated when the formula ran).</summary>
        Public Property Rows As New List(Of ExpectationRow)
        Public Property Warnings As New List(Of String)
        ''' <summary>Trigger (Sub) calls recorded during the run, in order.</summary>
        Public Property TriggerCalls As New List(Of String)

        Public ReadOnly Property Ok As Boolean
            Get
                Return Status = CaseStatus.Passed
            End Get
        End Property
    End Class

    ''' <summary>Generates, compiles and runs a single formula case, returning a structured result.</summary>
    Public NotInheritable Class TestPipeline

        Public Shared Function Execute(name As String, manifest As ApiManifest,
                                       formulaCode As String, cfg As TestConfig) As CaseResult
            Dim result As New CaseResult With {.Name = name}

            Dim harness = HarnessGenerator.Generate(manifest, formulaCode, cfg)
            Dim compiled = VbCompiler.Compile(harness)

            result.CompileWarnings.AddRange(
                compiled.Diagnostics.Where(Function(d) d.Severity = DiagnosticSeverity.Warning))

            If Not compiled.Success Then
                result.Status = CaseStatus.CompileError
                result.CompileErrors.AddRange(compiled.Errors)
                Return result
            End If

            Dim run = FormulaRunner.Run(compiled.Assembly, harness, manifest, cfg)
            result.Warnings.AddRange(run.Warnings)
            result.TriggerCalls.AddRange(run.TriggerCalls)

            If Not run.Success Then
                result.Status = CaseStatus.RuntimeError
                result.RuntimeError = run.RuntimeError
                result.RuntimeFormulaLine = run.RuntimeFormulaLine
                Return result
            End If

            result.Rows = ResultReporter.Evaluate(manifest, cfg, run)
            Dim anyFail = cfg.HasExpect AndAlso result.Rows.Any(Function(r) r.HasExpectation AndAlso Not r.Pass)
            result.Status = If(anyFail, CaseStatus.AssertionFailed, CaseStatus.Passed)
            Return result
        End Function

    End Class

End Namespace
