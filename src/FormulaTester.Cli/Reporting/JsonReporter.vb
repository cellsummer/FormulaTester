Imports System.Globalization
Imports System.Text.Json
Imports System.Text.Json.Nodes
Imports FormulaTester.Analysis
Imports FormulaTester.Running

Namespace Reporting

    ''' <summary>Renders machine-readable JSON for the Python orchestrator to consume.</summary>
    Public NotInheritable Class JsonReporter

        Private Shared ReadOnly Indented As New JsonSerializerOptions With {
            .WriteIndented = True,
            .PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }

        ''' <summary>JSON for `analyze`: referenced members + unknown identifiers.</summary>
        Public Shared Function Render(report As ReferenceReport) As String
            Return JsonSerializer.Serialize(report, Indented)
        End Function

        ''' <summary>JSON for `run`: status, outputs, expectations, triggers, and any errors.</summary>
        Public Shared Function Render(result As CaseResult) As String
            Dim root As New JsonObject()
            root("name") = result.Name
            root("status") = StatusText(result.Status)

            ' outputs: { name: value }
            Dim outputs As New JsonObject()
            For Each r In result.Rows
                outputs(r.Name) = ToNode(r.Actual)
            Next
            root("outputs") = outputs

            ' expectations: only outputs that had an expectation
            Dim expectations As New JsonArray()
            For Each r In result.Rows
                If r.HasExpectation Then
                    expectations.Add(New JsonObject From {
                        {"name", r.Name},
                        {"actual", ToNode(r.Actual)},
                        {"expected", ToNode(r.Expected)},
                        {"pass", JsonValue.Create(r.Pass)}
                    })
                End If
            Next
            root("expectations") = expectations

            ' triggers: ordered call strings
            Dim triggers As New JsonArray()
            For Each t In result.TriggerCalls
                triggers.Add(JsonValue.Create(t))
            Next
            root("triggers") = triggers

            ' compileErrors
            Dim compileErrors As New JsonArray()
            For Each d In result.CompileErrors
                compileErrors.Add(New JsonObject From {
                    {"formulaLine", JsonValue.Create(d.FormulaLine)},
                    {"column", JsonValue.Create(d.Column)},
                    {"id", d.Id},
                    {"message", d.Message}
                })
            Next
            root("compileErrors") = compileErrors

            ' runtimeError: object or null
            If result.Status = CaseStatus.RuntimeError Then
                root("runtimeError") = New JsonObject From {
                    {"formulaLine", JsonValue.Create(result.RuntimeFormulaLine)},
                    {"message", result.RuntimeError}
                }
            Else
                root("runtimeError") = Nothing
            End If

            ' warnings
            Dim warnings As New JsonArray()
            For Each w In result.Warnings
                warnings.Add(JsonValue.Create(w))
            Next
            root("warnings") = warnings

            Return root.ToJsonString(Indented)
        End Function

        Public Shared Function StatusText(status As CaseStatus) As String
            Select Case status
                Case CaseStatus.Passed : Return "pass"
                Case CaseStatus.AssertionFailed : Return "fail"
                Case CaseStatus.CompileError : Return "compileError"
                Case Else : Return "runtimeError"
            End Select
        End Function

        Private Shared Function ToNode(value As Object) As JsonNode
            If value Is Nothing Then Return Nothing
            If TypeOf value Is Boolean Then Return JsonValue.Create(CBool(value))
            If TypeOf value Is String Then Return JsonValue.Create(CStr(value))

            Select Case Type.GetTypeCode(value.GetType())
                Case TypeCode.Byte, TypeCode.SByte, TypeCode.Int16, TypeCode.Int32, TypeCode.Int64,
                     TypeCode.UInt16, TypeCode.UInt32, TypeCode.UInt64
                    Return JsonValue.Create(Convert.ToInt64(value, CultureInfo.InvariantCulture))
                Case TypeCode.Single, TypeCode.Double, TypeCode.Decimal
                    Return JsonValue.Create(Convert.ToDouble(value, CultureInfo.InvariantCulture))
                Case Else
                    Return JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture))
            End Select
        End Function

    End Class

End Namespace
