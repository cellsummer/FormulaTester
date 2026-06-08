Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports FormulaTester.Config
Imports FormulaTester.Manifest

Namespace Codegen

    ''' <summary>The generated VB harness source plus the info needed to run it and map errors.</summary>
    Public NotInheritable Class GeneratedHarness
        Public Property Source As String
        ''' <summary>1-based line in <see cref="Source"/> at which the user's formula line 1 begins.</summary>
        Public Property FormulaStartLine As Integer
        ''' <summary>Number of formula lines injected (for mapping diagnostics back to the formula).</summary>
        Public Property FormulaLineCount As Integer
        Public Property ModuleFullName As String = "Generated.FormulaHarness"
        Public Property RunMethodName As String = "RunFormula"
    End Class

    ''' <summary>
    ''' Wraps a raw formula snippet in a VB module that declares the entire API surface
    ''' (inputs/outputs as fields, functions as sequenced-return mocks) so any formula compiles.
    ''' </summary>
    Public NotInheritable Class HarnessGenerator

        Public Const ModuleName As String = "FormulaHarness"
        Public Const NamespaceName As String = "Generated"
        Public Const RunMethod As String = "RunFormula"
        ''' <summary>Module field (List(Of String)) holding each trigger call, formatted, in order.</summary>
        Public Const TriggerLogField As String = "__TriggerLog"

        Public Shared Function SeqFieldName(funcName As String) As String
            Return "__" & funcName & "_Seq"
        End Function

        Public Shared Function IndexFieldName(funcName As String) As String
            Return "__" & funcName & "_Ix"
        End Function

        Public Shared Function Generate(manifest As ApiManifest, formulaCode As String, cfg As TestConfig) As GeneratedHarness
            Dim lines As New List(Of String)

            ' --- Option header (lenient defaults, overridable via config) ---
            lines.Add($"Option Strict {OptionValue(If(cfg?.OptionStrict, "Off"))}")
            lines.Add($"Option Explicit {OptionValue(If(cfg?.OptionExplicit, "On"))}")
            lines.Add($"Option Infer {OptionValue(If(cfg?.OptionInfer, "On"))}")
            lines.Add("")

            ' --- Imports ---
            For Each imp In ImportsFor(cfg)
                lines.Add($"Imports {imp}")
            Next
            lines.Add("")

            lines.Add($"Namespace {NamespaceName}")
            lines.Add($"    Module {ModuleName}")
            lines.Add("")

            ' --- Inputs ---
            lines.Add("        ' --- Inputs (set from config before the run) ---")
            For Each m In manifest.Inputs()
                lines.Add($"        Public {Bracket(m.Name)} As {m.TypeName}")
            Next
            lines.Add("")

            ' --- Outputs ---
            lines.Add("        ' --- Outputs (read back after the run) ---")
            For Each m In manifest.Outputs()
                lines.Add($"        Public {Bracket(m.Name)} As {m.TypeName}")
            Next
            lines.Add("")

            ' --- Mocked functions (sequenced returns, clamp to last) ---
            lines.Add("        ' --- Mocked functions: sequenced returns, clamp to last value ---")
            For Each m In manifest.Functions()
                EmitFunction(lines, m)
                lines.Add("")
            Next

            ' --- Trigger (Sub) infrastructure + mocks: record and trace each call ---
            Dim subs = manifest.Subs().ToList()
            If subs.Count > 0 Then
                lines.Add("        ' --- Triggers: void Subs mocked to record + print each call ---")
                lines.Add($"        Public {Bracket(TriggerLogField)} As New System.Collections.Generic.List(Of String)()")
                lines.Add("        Private Function __FmtArg(v As Object) As String")
                lines.Add("            If v Is Nothing Then Return ""Nothing""")
                lines.Add("            Dim q As String = Convert.ToChar(34).ToString()")
                lines.Add("            If TypeOf v Is String Then Return q & CStr(v) & q")
                lines.Add("            Return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)")
                lines.Add("        End Function")
                lines.Add("")
                For Each m In subs
                    EmitSub(lines, m)
                    lines.Add("")
                Next
            End If

            ' --- The formula body ---
            lines.Add($"        Public Sub {RunMethod}()")
            Dim formulaStart = lines.Count + 1  ' next added line is the first formula line (1-based)
            Dim formulaLines = SplitFormulaLines(formulaCode).ToList()
            For Each fl In formulaLines
                lines.Add(fl)
            Next
            lines.Add($"        End Sub")

            lines.Add($"    End Module")
            lines.Add($"End Namespace")

            Return New GeneratedHarness With {
                .Source = String.Join(Environment.NewLine, lines),
                .FormulaStartLine = formulaStart,
                .FormulaLineCount = formulaLines.Count,
                .ModuleFullName = $"{NamespaceName}.{ModuleName}",
                .RunMethodName = RunMethod
            }
        End Function

        Private Shared Sub EmitFunction(lines As List(Of String), m As MemberDef)
            Dim seqField = SeqFieldName(m.Name)
            Dim ixField = IndexFieldName(m.Name)
            Dim ret = m.TypeName
            Dim params = String.Join(", ", m.Parameters.Select(Function(p) $"{Bracket(p.Name)} As {p.TypeName}"))

            lines.Add($"        Public {Bracket(seqField)} As {ret}() = New {ret}() {{}}")
            lines.Add($"        Public {Bracket(ixField)} As Integer = 0")
            lines.Add($"        Public Function {Bracket(m.Name)}({params}) As {ret}")
            lines.Add($"            If {Bracket(seqField)}.Length = 0 Then Return CType(Nothing, {ret})")
            lines.Add($"            Dim __i As Integer = {Bracket(ixField)}")
            lines.Add($"            If __i > {Bracket(seqField)}.Length - 1 Then __i = {Bracket(seqField)}.Length - 1")
            lines.Add($"            {Bracket(ixField)} = {Bracket(ixField)} + 1")
            lines.Add($"            Return {Bracket(seqField)}(__i)")
            lines.Add($"        End Function")
        End Sub

        Private Shared Sub EmitSub(lines As List(Of String), m As MemberDef)
            Dim params = String.Join(", ", m.Parameters.Select(Function(p) $"{Bracket(p.Name)} As {p.TypeName}"))
            ' Build: New String() { __FmtArg(p1), __FmtArg(p2), ... }
            Dim argList = String.Join(", ", m.Parameters.Select(Function(p) $"__FmtArg({Bracket(p.Name)})"))
            Dim argArray = $"New String() {{{argList}}}"

            lines.Add($"        Public Sub {Bracket(m.Name)}({params})")
            lines.Add($"            {Bracket(TriggerLogField)}.Add(""{m.Name}("" & String.Join("", "", {argArray}) & "")"")")
            lines.Add($"        End Sub")
        End Sub

        Private Shared Function ImportsFor(cfg As TestConfig) As IEnumerable(Of String)
            If cfg IsNot Nothing AndAlso cfg.[Imports] IsNot Nothing AndAlso cfg.[Imports].Count > 0 Then
                Return cfg.[Imports]
            End If
            Return New String() {"System", "System.Math"}
        End Function

        Private Shared Function OptionValue(raw As String) As String
            Dim v = raw.Trim()
            If String.Equals(v, "On", StringComparison.OrdinalIgnoreCase) Then Return "On"
            Return "Off"
        End Function

        ''' <summary>Splits the formula into lines, preserving blank lines so line mapping stays exact.</summary>
        Private Shared Function SplitFormulaLines(formulaCode As String) As IEnumerable(Of String)
            If formulaCode Is Nothing Then formulaCode = String.Empty
            ' Normalize newlines, then split. Do not trim — keep verbatim for accurate columns.
            Dim normalized = formulaCode.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf)
            Return normalized.Split(ChrW(10))
        End Function

        Private Shared Function Bracket(name As String) As String
            Return "[" & name & "]"
        End Function

    End Class

End Namespace
