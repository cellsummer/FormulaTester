Imports System.Collections.Generic
Imports System.Linq
Imports FormulaTester.Running

Namespace Reporting

    ''' <summary>Prints a compact per-case summary for a suite/folder run and decides the exit code.</summary>
    Public NotInheritable Class SuiteReporter

        Public Shared Function Report(results As List(Of CaseResult)) As Integer
            For Each r In results
                Console.WriteLine($"{Label(r.Status)}  {r.Name}")

                For Each w In r.Warnings
                    Console.WriteLine($"        warning: {w}")
                Next

                For Each tc In r.TriggerCalls
                    Console.WriteLine($"        [trigger] {tc}")
                Next

                Select Case r.Status
                    Case CaseStatus.CompileError
                        For Each d In r.CompileErrors
                            Console.WriteLine($"        {d}")
                        Next
                    Case CaseStatus.RuntimeError
                        If r.RuntimeFormulaLine > 0 Then
                            Console.WriteLine($"        runtime error on formula line {r.RuntimeFormulaLine}: {r.RuntimeError}")
                        Else
                            Console.WriteLine($"        error: {r.RuntimeError}")
                        End If
                    Case CaseStatus.AssertionFailed
                        For Each row In r.Rows.Where(Function(x) x.HasExpectation AndAlso Not x.Pass)
                            Console.WriteLine($"        {row.Name}: actual {ResultReporter.Format(row.Actual)}, expected {ResultReporter.Format(row.Expected)}")
                        Next
                End Select
            Next

            Dim passed = Enumerable.Count(results, Function(r) r.Status = CaseStatus.Passed)
            Dim failed = Enumerable.Count(results, Function(r) r.Status = CaseStatus.AssertionFailed)
            Dim errored = Enumerable.Count(results, Function(r) r.Status = CaseStatus.CompileError OrElse r.Status = CaseStatus.RuntimeError)

            Console.WriteLine()
            Console.WriteLine($"{passed} passed, {failed} failed, {errored} errored  (of {results.Count})")

            If errored > 0 Then Return ExitCodes.Error
            If failed > 0 Then Return ExitCodes.AssertionFailed
            Return ExitCodes.Ok
        End Function

        Private Shared Function Label(status As CaseStatus) As String
            Select Case status
                Case CaseStatus.Passed : Return "PASS "
                Case CaseStatus.AssertionFailed : Return "FAIL "
                Case Else : Return "ERROR"
            End Select
        End Function

    End Class

End Namespace
