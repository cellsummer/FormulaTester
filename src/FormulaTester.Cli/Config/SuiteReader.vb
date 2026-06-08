Imports System.Collections.Generic
Imports System.IO
Imports System.Text.Json

Namespace Config

    ''' <summary>
    ''' Parses a suite file:
    ''' {
    '''   "manifest": "api.csv",
    '''   "defaults": { inputs / functions / options },
    '''   "tests": [ { "name", "formula", inputs / functions / expect / options }, ... ]
    ''' }
    ''' Each test is merged over "defaults" (test values win per key).
    ''' </summary>
    Public NotInheritable Class SuiteReader

        Public Shared Function FromFile(path As String) As SuiteConfig
            Return Parse(File.ReadAllText(path))
        End Function

        Public Shared Function Parse(json As String) As SuiteConfig
            Dim suite As New SuiteConfig()

            Using doc = JsonDocument.Parse(json, ConfigReader.DocOptions)
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then
                    Throw New FormatException("Suite root must be a JSON object.")
                End If

                suite.ManifestPath = ConfigReader.GetString(root, "manifest")

                Dim defaults As TestConfig
                Dim defaultsEl As JsonElement
                If root.TryGetProperty("defaults", defaultsEl) AndAlso defaultsEl.ValueKind = JsonValueKind.Object Then
                    defaults = ConfigReader.FromElement(defaultsEl)
                Else
                    defaults = New TestConfig()
                End If

                Dim testsEl As JsonElement
                If Not root.TryGetProperty("tests", testsEl) OrElse testsEl.ValueKind <> JsonValueKind.Array Then
                    Throw New FormatException("Suite must contain a ""tests"" array.")
                End If

                Dim index As Integer = 0
                For Each testEl In testsEl.EnumerateArray()
                    index += 1
                    If testEl.ValueKind <> JsonValueKind.Object Then
                        Throw New FormatException($"Suite test #{index} must be a JSON object.")
                    End If

                    Dim caseCfg = ConfigReader.FromElement(testEl)
                    Dim effective = Merge(defaults, caseCfg)

                    Dim name = ConfigReader.GetString(testEl, "name")
                    If String.IsNullOrWhiteSpace(name) Then
                        name = If(effective.FormulaPath, $"test #{index}")
                    End If

                    suite.Cases.Add(New SuiteCase With {.Name = name, .Config = effective})
                Next
            End Using

            Return suite
        End Function

        ''' <summary>Produces an effective config: a copy of <paramref name="defaults"/> with <paramref name="case_"/> overlaid.</summary>
        Public Shared Function Merge(defaults As TestConfig, case_ As TestConfig) As TestConfig
            Dim result As New TestConfig()

            ' Inputs / functions / expect: start from defaults, override per key.
            For Each kv In defaults.Inputs : result.Inputs(kv.Key) = kv.Value : Next
            For Each kv In case_.Inputs : result.Inputs(kv.Key) = kv.Value : Next

            For Each kv In defaults.Functions : result.Functions(kv.Key) = kv.Value : Next
            For Each kv In case_.Functions : result.Functions(kv.Key) = kv.Value : Next

            For Each kv In defaults.Expect : result.Expect(kv.Key) = kv.Value : Next
            For Each kv In case_.Expect : result.Expect(kv.Key) = kv.Value : Next
            result.HasExpect = defaults.HasExpect OrElse case_.HasExpect

            ' Scalars / options: the case wins when set, else the default.
            result.FormulaPath = If(case_.FormulaPath, defaults.FormulaPath)
            result.ManifestPath = If(case_.ManifestPath, defaults.ManifestPath)
            result.OptionStrict = If(case_.OptionStrict, defaults.OptionStrict)
            result.OptionExplicit = If(case_.OptionExplicit, defaults.OptionExplicit)
            result.OptionInfer = If(case_.OptionInfer, defaults.OptionInfer)
            result.[Imports] = If(case_.[Imports], defaults.[Imports])

            Return result
        End Function

    End Class

End Namespace
