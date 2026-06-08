Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Text
Imports Microsoft.CodeAnalysis
Imports Microsoft.CodeAnalysis.Emit
Imports Microsoft.CodeAnalysis.Text
Imports Microsoft.CodeAnalysis.VisualBasic
Imports FormulaTester.Codegen

Namespace Compilation

    ''' <summary>A compile diagnostic with its location mapped back to the formula when possible.</summary>
    Public NotInheritable Class MappedDiagnostic
        Public Property Severity As DiagnosticSeverity
        Public Property Id As String
        Public Property Message As String
        Public Property GeneratedLine As Integer    ' 1-based, in the generated source
        Public Property Column As Integer            ' 1-based
        ''' <summary>1-based formula line, or 0 if the diagnostic is in generated scaffolding.</summary>
        Public Property FormulaLine As Integer

        Public Overrides Function ToString() As String
            Dim where As String =
                If(FormulaLine > 0,
                   $"Formula line {FormulaLine}",
                   $"(harness line {GeneratedLine})")
            Return $"{Severity} {Id}: {Message}  [{where}, col {Column}]"
        End Function
    End Class

    Public NotInheritable Class CompileResult
        Public Property Success As Boolean
        Public Property [Assembly] As [Assembly]
        Public Property Diagnostics As New List(Of MappedDiagnostic)
        Public Property GeneratedSource As String

        Public ReadOnly Property Errors As IEnumerable(Of MappedDiagnostic)
            Get
                Return Diagnostics.Where(Function(d) d.Severity = DiagnosticSeverity.Error)
            End Get
        End Property
    End Class

    ''' <summary>Compiles the generated harness in-memory with Roslyn and loads it (with PDB).</summary>
    Public NotInheritable Class VbCompiler

        Private Shared _references As MetadataReference()

        Public Shared Function Compile(harness As GeneratedHarness) As CompileResult
            ' An explicit encoding is required so Roslyn can emit a PDB (for runtime line mapping).
            Dim srcText = SourceText.From(harness.Source, Encoding.UTF8)
            Dim tree = VisualBasicSyntaxTree.ParseText(srcText, path:="formula.vb")

            Dim options As New VisualBasicCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel:=OptimizationLevel.Debug)

            Dim compilation = VisualBasicCompilation.Create(
                assemblyName:="FormulaHarness_" & Guid.NewGuid().ToString("N"),
                syntaxTrees:={tree},
                references:=GetReferences(),
                options:=options)

            Dim result As New CompileResult With {.GeneratedSource = harness.Source}

            Using peStream As New MemoryStream()
                Using pdbStream As New MemoryStream()
                    Dim emitResult As EmitResult = compilation.Emit(
                        peStream, pdbStream,
                        options:=New EmitOptions(debugInformationFormat:=DebugInformationFormat.PortablePdb))

                    For Each diag In emitResult.Diagnostics
                        If diag.Severity = DiagnosticSeverity.Hidden Then Continue For
                        result.Diagnostics.Add(Map(diag, harness))
                    Next

                    result.Success = emitResult.Success
                    If emitResult.Success Then
                        peStream.Seek(0, SeekOrigin.Begin)
                        pdbStream.Seek(0, SeekOrigin.Begin)
                        result.Assembly = [Assembly].Load(peStream.ToArray(), pdbStream.ToArray())
                    End If
                End Using
            End Using

            Return result
        End Function

        Private Shared Function Map(diag As Diagnostic, harness As GeneratedHarness) As MappedDiagnostic
            Dim span = diag.Location.GetLineSpan()
            Dim genLine = span.StartLinePosition.Line + 1   ' 0-based -> 1-based
            Dim col = span.StartLinePosition.Character + 1

            Dim formulaLine As Integer = 0
            Dim lastFormulaLine = harness.FormulaStartLine + harness.FormulaLineCount - 1
            If genLine >= harness.FormulaStartLine AndAlso genLine <= lastFormulaLine Then
                formulaLine = genLine - harness.FormulaStartLine + 1
            End If

            Return New MappedDiagnostic With {
                .Severity = diag.Severity,
                .Id = diag.Id,
                .Message = diag.GetMessage(),
                .GeneratedLine = genLine,
                .Column = col,
                .FormulaLine = formulaLine
            }
        End Function

        ''' <summary>Metadata references = every trusted platform assembly of the running runtime.</summary>
        Friend Shared Function GetReferences() As MetadataReference()
            If _references IsNot Nothing Then Return _references

            Dim refs As New List(Of MetadataReference)
            Dim tpa = TryCast(AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"), String)
            If Not String.IsNullOrEmpty(tpa) Then
                For Each asmPath In tpa.Split(IO.Path.PathSeparator)
                    If asmPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) AndAlso File.Exists(asmPath) Then
                        Try
                            refs.Add(MetadataReference.CreateFromFile(asmPath))
                        Catch
                            ' Skip assemblies that can't be read as references.
                        End Try
                    End If
                Next
            End If

            _references = refs.ToArray()
            Return _references
        End Function

    End Class

End Namespace
