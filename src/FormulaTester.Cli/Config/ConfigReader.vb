Imports System.Collections.Generic
Imports System.IO
Imports System.Text.Json

Namespace Config

    ''' <summary>Parses a JSON test config into a <see cref="TestConfig"/>.</summary>
    Public NotInheritable Class ConfigReader

        Public Shared ReadOnly DocOptions As New JsonDocumentOptions With {
            .AllowTrailingCommas = True,
            .CommentHandling = JsonCommentHandling.Skip
        }

        Public Shared Function FromFile(path As String) As TestConfig
            Return Parse(File.ReadAllText(path))
        End Function

        Public Shared Function Parse(json As String) As TestConfig
            Using doc = JsonDocument.Parse(json, DocOptions)
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then
                    Throw New FormatException("Test config root must be a JSON object.")
                End If
                Return FromElement(root)
            End Using
        End Function

        ''' <summary>
        ''' Builds a <see cref="TestConfig"/> from an already-parsed JSON object.
        ''' Reused for suite defaults and per-test cases (see <see cref="SuiteReader"/>).
        ''' </summary>
        Public Shared Function FromElement(root As JsonElement) As TestConfig
            Dim cfg As New TestConfig()

            cfg.FormulaPath = GetString(root, "formula")
            cfg.ManifestPath = GetString(root, "manifest")

            ' inputs: { name: value, ... }
            Dim inputsEl As JsonElement
            If root.TryGetProperty("inputs", inputsEl) AndAlso inputsEl.ValueKind = JsonValueKind.Object Then
                For Each prop In inputsEl.EnumerateObject()
                    cfg.Inputs(prop.Name) = prop.Value.Clone()
                Next
            End If

            ' functions: { name: scalar | [seq...] }
            Dim funcsEl As JsonElement
            If root.TryGetProperty("functions", funcsEl) AndAlso funcsEl.ValueKind = JsonValueKind.Object Then
                For Each prop In funcsEl.EnumerateObject()
                    Dim seq As New List(Of JsonElement)
                    If prop.Value.ValueKind = JsonValueKind.Array Then
                        For Each item In prop.Value.EnumerateArray()
                            seq.Add(item.Clone())
                        Next
                    Else
                        seq.Add(prop.Value.Clone())
                    End If
                    cfg.Functions(prop.Name) = seq
                Next
            End If

            ' expect: { name: value, ... }
            Dim expectEl As JsonElement
            If root.TryGetProperty("expect", expectEl) AndAlso expectEl.ValueKind = JsonValueKind.Object Then
                cfg.HasExpect = True
                For Each prop In expectEl.EnumerateObject()
                    cfg.Expect(prop.Name) = prop.Value.Clone()
                Next
            End If

            ' options: { optionStrict, optionExplicit, optionInfer, imports: [...] }
            Dim optsEl As JsonElement
            If root.TryGetProperty("options", optsEl) AndAlso optsEl.ValueKind = JsonValueKind.Object Then
                cfg.OptionStrict = GetString(optsEl, "optionStrict")
                cfg.OptionExplicit = GetString(optsEl, "optionExplicit")
                cfg.OptionInfer = GetString(optsEl, "optionInfer")

                Dim importsEl As JsonElement
                If optsEl.TryGetProperty("imports", importsEl) AndAlso importsEl.ValueKind = JsonValueKind.Array Then
                    cfg.[Imports] = New List(Of String)
                    For Each item In importsEl.EnumerateArray()
                        If item.ValueKind = JsonValueKind.String Then
                            cfg.[Imports].Add(item.GetString())
                        End If
                    Next
                End If
            End If

            Return cfg
        End Function

        Friend Shared Function GetString(parent As JsonElement, name As String) As String
            Dim el As JsonElement
            If parent.TryGetProperty(name, el) AndAlso el.ValueKind = JsonValueKind.String Then
                Return el.GetString()
            End If
            Return Nothing
        End Function

    End Class

End Namespace
