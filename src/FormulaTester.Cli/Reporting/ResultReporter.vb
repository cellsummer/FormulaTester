Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports FormulaTester.Common
Imports FormulaTester.Compilation
Imports FormulaTester.Config
Imports FormulaTester.Manifest

Namespace Reporting

    ''' <summary>Process exit codes shared by the CLI.</summary>
    Public NotInheritable Class ExitCodes
        Public Const Ok As Integer = 0
        Public Const [Error] As Integer = 1          ' bad args, compile error, runtime error
        Public Const AssertionFailed As Integer = 2  ' ran fine, but an expectation didn't match
    End Class

    ''' <summary>One output's evaluated result: actual value and, if expected, the comparison outcome.</summary>
    Public NotInheritable Class ExpectationRow
        Public Property Name As String
        Public Property Actual As Object
        Public Property Expected As Object
        Public Property HasExpectation As Boolean
        Public Property Pass As Boolean
    End Class

    ''' <summary>Prints run outputs and expectation results, and decides the exit code.</summary>
    Public NotInheritable Class ResultReporter

        Private Const FloatTolerance As Double = 0.000000001  ' 1e-9 absolute+relative

        ''' <summary>Evaluates every manifest output against the config's expectations (if any).</summary>
        Public Shared Function Evaluate(manifest As ApiManifest, cfg As TestConfig, run As RunResult) As List(Of ExpectationRow)
            Dim rows As New List(Of ExpectationRow)
            For Each m In manifest.Outputs()
                Dim actual As Object = Nothing
                run.Outputs.TryGetValue(m.Name, actual)

                Dim row As New ExpectationRow With {.Name = m.Name, .Actual = actual}

                Dim expEl As System.Text.Json.JsonElement
                If cfg.HasExpect AndAlso cfg.Expect.TryGetValue(m.Name, expEl) Then
                    row.HasExpectation = True
                    row.Expected = VbTypes.FromJson(expEl, m.TypeName)
                    row.Pass = ValuesMatch(row.Expected, actual)
                End If
                rows.Add(row)
            Next
            Return rows
        End Function

        Public Shared Function Report(manifest As ApiManifest, cfg As TestConfig, run As RunResult) As Integer
            For Each w In run.Warnings
                Console.WriteLine($"warning: {w}")
            Next
            If run.Warnings.Count > 0 Then Console.WriteLine()

            ' Trigger calls happen before any later runtime error, so show them first.
            If run.TriggerCalls.Count > 0 Then
                Console.WriteLine($"Trigger calls ({run.TriggerCalls.Count}):")
                For i = 0 To run.TriggerCalls.Count - 1
                    Console.WriteLine($"  {i + 1}. {run.TriggerCalls(i)}")
                Next
                Console.WriteLine()
            End If

            ' Runtime failure: report and bail.
            If Not run.Success Then
                If run.RuntimeFormulaLine > 0 Then
                    Console.Error.WriteLine($"Runtime error on formula line {run.RuntimeFormulaLine}: {run.RuntimeError}")
                Else
                    Console.Error.WriteLine($"Runtime error: {run.RuntimeError}")
                End If
                Return ExitCodes.Error
            End If

            Dim evaluated = Evaluate(manifest, cfg, run)
            Dim anyFail As Boolean = False

            Dim tableRows As New List(Of String())
            tableRows.Add(If(cfg.HasExpect,
                             New String() {"Output", "Actual", "Expected", "Status"},
                             New String() {"Output", "Actual"}))

            For Each r In evaluated
                If cfg.HasExpect Then
                    If r.HasExpectation Then
                        If Not r.Pass Then anyFail = True
                        tableRows.Add({r.Name, Format(r.Actual), Format(r.Expected), If(r.Pass, "PASS", "FAIL")})
                    Else
                        tableRows.Add({r.Name, Format(r.Actual), "(no expectation)", "-"})
                    End If
                Else
                    tableRows.Add({r.Name, Format(r.Actual)})
                End If
            Next

            PrintTable(tableRows)

            If cfg.HasExpect Then
                Console.WriteLine()
                If anyFail Then
                    Console.WriteLine("RESULT: FAIL")
                    Return ExitCodes.AssertionFailed
                Else
                    Console.WriteLine("RESULT: PASS")
                End If
            End If

            Return ExitCodes.Ok
        End Function

        Public Shared Function ValuesMatch(expected As Object, actual As Object) As Boolean
            If expected Is Nothing AndAlso actual Is Nothing Then Return True
            If expected Is Nothing OrElse actual Is Nothing Then Return False

            If IsNumeric(expected) AndAlso IsNumeric(actual) Then
                Dim e = Convert.ToDouble(expected, CultureInfo.InvariantCulture)
                Dim a = Convert.ToDouble(actual, CultureInfo.InvariantCulture)
                Dim diff = Math.Abs(e - a)
                Return diff <= FloatTolerance OrElse diff <= FloatTolerance * Math.Max(Math.Abs(e), Math.Abs(a))
            End If

            Return Object.Equals(expected, actual)
        End Function

        Private Shared Function IsNumeric(value As Object) As Boolean
            Return TypeOf value Is Double OrElse TypeOf value Is Single OrElse TypeOf value Is Decimal OrElse
                   TypeOf value Is Integer OrElse TypeOf value Is Long OrElse TypeOf value Is Short OrElse
                   TypeOf value Is Byte OrElse TypeOf value Is SByte OrElse
                   TypeOf value Is UInteger OrElse TypeOf value Is ULong OrElse TypeOf value Is UShort
        End Function

        Public Shared Function Format(value As Object) As String
            If value Is Nothing Then Return "Nothing"
            If TypeOf value Is Boolean Then Return value.ToString()
            If TypeOf value Is IFormattable Then
                Return DirectCast(value, IFormattable).ToString(Nothing, CultureInfo.InvariantCulture)
            End If
            Return value.ToString()
        End Function

        Friend Shared Sub PrintTable(rows As List(Of String()))
            If rows.Count = 0 Then Return
            Dim cols = rows(0).Length
            Dim widths(cols - 1) As Integer
            For Each r In rows
                For c = 0 To cols - 1
                    widths(c) = Math.Max(widths(c), If(r(c), "").Length)
                Next
            Next

            Dim sb As New StringBuilder()
            For ri = 0 To rows.Count - 1
                Dim r = rows(ri)
                For c = 0 To cols - 1
                    If c > 0 Then sb.Append("  ")
                    sb.Append((If(r(c), "")).PadRight(widths(c)))
                Next
                sb.AppendLine()
                If ri = 0 Then
                    For c = 0 To cols - 1
                        If c > 0 Then sb.Append("  ")
                        sb.Append(New String("-"c, widths(c)))
                    Next
                    sb.AppendLine()
                End If
            Next
            Console.Write(sb.ToString())
        End Sub

    End Class

End Namespace
