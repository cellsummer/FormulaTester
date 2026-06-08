Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports Microsoft.CodeAnalysis
Imports Microsoft.CodeAnalysis.Text
Imports Microsoft.CodeAnalysis.VisualBasic
Imports Microsoft.CodeAnalysis.VisualBasic.Syntax
Imports FormulaTester.Codegen
Imports FormulaTester.Compilation
Imports FormulaTester.Config
Imports FormulaTester.Manifest

Namespace Analysis

    ''' <summary>Which manifest members a formula references, plus identifiers it uses that aren't known.</summary>
    Public NotInheritable Class ReferenceReport
        Public Property Inputs As New List(Of String)
        Public Property Outputs As New List(Of String)
        Public Property Functions As New List(Of String)
        Public Property Subs As New List(Of String)
        ''' <summary>Identifiers used by the formula that bind to nothing — likely missing from the manifest.</summary>
        Public Property Unknown As New List(Of String)
    End Class

    ''' <summary>
    ''' Detects which API members a formula references by binding identifiers in the formula
    ''' region against a compiled harness (so locals and framework calls are excluded precisely).
    ''' Works even when the formula has compile errors.
    ''' </summary>
    Public NotInheritable Class ReferenceAnalyzer

        Public Shared Function Analyze(manifest As ApiManifest, formulaCode As String, cfg As TestConfig) As ReferenceReport
            Dim harness = HarnessGenerator.Generate(manifest, formulaCode, cfg)

            Dim srcText = SourceText.From(harness.Source, Encoding.UTF8)
            Dim tree = VisualBasicSyntaxTree.ParseText(srcText, path:="formula.vb")
            Dim compilation = VisualBasicCompilation.Create(
                "FormulaAnalysis",
                {tree},
                VbCompiler.GetReferences(),
                New VisualBasicCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            Dim model = compilation.GetSemanticModel(tree)

            ' Look up manifest names case-insensitively to classify resolved symbols.
            Dim inputs = NameSet(manifest.Inputs())
            Dim outputs = NameSet(manifest.Outputs())
            Dim funcs = NameSet(manifest.Functions())
            Dim subs = NameSet(manifest.Subs())

            Dim report As New ReferenceReport()
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim firstLine = harness.FormulaStartLine
            Dim lastLine = harness.FormulaStartLine + harness.FormulaLineCount - 1

            Dim root = tree.GetRoot()
            For Each idNode In root.DescendantNodes().OfType(Of IdentifierNameSyntax)()
                ' Restrict to identifiers inside the formula region.
                Dim line = idNode.GetLocation().GetLineSpan().StartLinePosition.Line + 1
                If line < firstLine OrElse line > lastLine Then Continue For

                Dim name = idNode.Identifier.ValueText
                If String.IsNullOrEmpty(name) Then Continue For

                ' Skip the right side of a member access (e.g. the "Sqrt" in Math.Sqrt).
                Dim memberAccess = TryCast(idNode.Parent, MemberAccessExpressionSyntax)
                If memberAccess IsNot Nothing AndAlso memberAccess.Name Is idNode Then Continue For

                Dim symbol = model.GetSymbolInfo(idNode).Symbol

                If symbol Is Nothing Then
                    ' Unresolved: an identifier the formula uses that binds to nothing.
                    If Not IsManifestName(name, inputs, outputs, funcs, subs) Then
                        AddUnique(report.Unknown, seen, name)
                    End If
                    Continue For
                End If

                ' Only count members declared on our harness module (not locals/framework).
                Dim container = symbol.ContainingType
                If container Is Nothing OrElse Not String.Equals(container.Name, HarnessGenerator.ModuleName, StringComparison.Ordinal) Then
                    Continue For
                End If

                Dim isField = TypeOf symbol Is IFieldSymbol      ' inputs/outputs are fields
                Dim isMethod = TypeOf symbol Is IMethodSymbol     ' functions/subs are methods

                If isField AndAlso inputs.Contains(name) Then
                    AddUnique(report.Inputs, seen, Canonical(manifest.Inputs(), name))
                ElseIf isField AndAlso outputs.Contains(name) Then
                    AddUnique(report.Outputs, seen, Canonical(manifest.Outputs(), name))
                ElseIf isMethod AndAlso funcs.Contains(name) Then
                    AddUnique(report.Functions, seen, Canonical(manifest.Functions(), name))
                ElseIf isMethod AndAlso subs.Contains(name) Then
                    AddUnique(report.Subs, seen, Canonical(manifest.Subs(), name))
                End If
            Next

            report.Inputs.Sort(StringComparer.OrdinalIgnoreCase)
            report.Outputs.Sort(StringComparer.OrdinalIgnoreCase)
            report.Functions.Sort(StringComparer.OrdinalIgnoreCase)
            report.Subs.Sort(StringComparer.OrdinalIgnoreCase)
            report.Unknown.Sort(StringComparer.OrdinalIgnoreCase)
            Return report
        End Function

        Private Shared Function NameSet(members As IEnumerable(Of MemberDef)) As HashSet(Of String)
            Return New HashSet(Of String)(members.Select(Function(m) m.Name), StringComparer.OrdinalIgnoreCase)
        End Function

        Private Shared Function IsManifestName(name As String, ParamArray sets As HashSet(Of String)()) As Boolean
            Return sets.Any(Function(s) s.Contains(name))
        End Function

        ''' <summary>Returns the manifest's canonical casing for a referenced name.</summary>
        Private Shared Function Canonical(members As IEnumerable(Of MemberDef), name As String) As String
            Dim m = members.FirstOrDefault(Function(x) String.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))
            Return If(m IsNot Nothing, m.Name, name)
        End Function

        Private Shared Sub AddUnique(target As List(Of String), seen As HashSet(Of String), value As String)
            If seen.Add(value) Then target.Add(value)
        End Sub

    End Class

End Namespace
