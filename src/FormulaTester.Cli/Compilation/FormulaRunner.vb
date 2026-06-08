Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Linq
Imports System.Reflection
Imports FormulaTester.Codegen
Imports FormulaTester.Common
Imports FormulaTester.Config
Imports FormulaTester.Manifest

Namespace Compilation

    Public NotInheritable Class RunResult
        Public Property Success As Boolean
        ''' <summary>Output name -> value, read back after the formula ran.</summary>
        Public Property Outputs As New Dictionary(Of String, Object)(StringComparer.OrdinalIgnoreCase)
        ''' <summary>Non-fatal notes (e.g. config referenced an unknown input/function).</summary>
        Public Property Warnings As New List(Of String)
        ''' <summary>Each trigger (Sub) call, formatted with arguments, in execution order.</summary>
        Public Property TriggerCalls As New List(Of String)
        Public Property RuntimeError As String
        ''' <summary>1-based formula line of the runtime error, or 0 if unknown.</summary>
        Public Property RuntimeFormulaLine As Integer
    End Class

    ''' <summary>Sets mock inputs, installs sequenced function returns, runs the formula, reads outputs.</summary>
    Public NotInheritable Class FormulaRunner

        Private Const Flags As BindingFlags =
            BindingFlags.Public Or BindingFlags.NonPublic Or BindingFlags.Static Or BindingFlags.IgnoreCase

        Public Shared Function Run(asm As [Assembly], harness As GeneratedHarness,
                                   manifest As ApiManifest, cfg As TestConfig) As RunResult
            Dim result As New RunResult()
            Dim moduleType = asm.GetType(harness.ModuleFullName, throwOnError:=True)

            ApplyInputs(moduleType, manifest, cfg, result)
            ApplyFunctionSequences(moduleType, manifest, cfg, result)

            Dim runMethod = moduleType.GetMethod(harness.RunMethodName, Flags)
            If runMethod Is Nothing Then
                Throw New MissingMethodException(harness.ModuleFullName, harness.RunMethodName)
            End If

            Try
                runMethod.Invoke(Nothing, Nothing)
                result.Success = True
            Catch tie As TargetInvocationException
                Dim ex = If(tie.InnerException, tie)
                result.Success = False
                result.RuntimeError = $"{ex.GetType().Name}: {ex.Message}"
                result.RuntimeFormulaLine = FindFormulaLine(ex, harness)
            End Try

            ReadTriggerCalls(moduleType, result)
            ReadOutputs(moduleType, manifest, result)
            Return result
        End Function

        Private Shared Sub ReadTriggerCalls(moduleType As Type, result As RunResult)
            Dim field = moduleType.GetField(HarnessGenerator.TriggerLogField, Flags)
            If field Is Nothing Then Return
            Dim log = TryCast(field.GetValue(Nothing), IEnumerable(Of String))
            If log IsNot Nothing Then result.TriggerCalls.AddRange(log)
        End Sub

        Private Shared Sub ApplyInputs(moduleType As Type, manifest As ApiManifest, cfg As TestConfig, result As RunResult)
            Dim known = New HashSet(Of String)(manifest.Inputs().Select(Function(m) m.Name), StringComparer.OrdinalIgnoreCase)
            For Each kv In cfg.Inputs
                If Not known.Contains(kv.Key) Then
                    result.Warnings.Add($"Input '{kv.Key}' is in the config but not in the manifest; ignored.")
                    Continue For
                End If
                Dim field = moduleType.GetField(kv.Key, Flags)
                If field Is Nothing Then Continue For
                field.SetValue(Nothing, VbTypes.FromJson(kv.Value, field.FieldType))
            Next
        End Sub

        Private Shared Sub ApplyFunctionSequences(moduleType As Type, manifest As ApiManifest, cfg As TestConfig, result As RunResult)
            Dim known = New HashSet(Of String)(manifest.Functions().Select(Function(m) m.Name), StringComparer.OrdinalIgnoreCase)
            For Each kv In cfg.Functions
                If Not known.Contains(kv.Key) Then
                    result.Warnings.Add($"Function '{kv.Key}' is in the config but not in the manifest; ignored.")
                    Continue For
                End If

                Dim seqField = moduleType.GetField(HarnessGenerator.SeqFieldName(kv.Key), Flags)
                Dim ixField = moduleType.GetField(HarnessGenerator.IndexFieldName(kv.Key), Flags)
                If seqField Is Nothing OrElse ixField Is Nothing Then Continue For

                Dim elemType = seqField.FieldType.GetElementType()
                Dim arr = Array.CreateInstance(elemType, kv.Value.Count)
                For i = 0 To kv.Value.Count - 1
                    arr.SetValue(VbTypes.FromJson(kv.Value(i), elemType), i)
                Next
                seqField.SetValue(Nothing, arr)
                ixField.SetValue(Nothing, 0)
            Next
        End Sub

        Private Shared Sub ReadOutputs(moduleType As Type, manifest As ApiManifest, result As RunResult)
            For Each m In manifest.Outputs()
                Dim field = moduleType.GetField(m.Name, Flags)
                If field Is Nothing Then Continue For
                result.Outputs(m.Name) = field.GetValue(Nothing)
            Next
        End Sub

        ''' <summary>Walks the exception's stack for the RunFormula frame and maps its line to the formula.</summary>
        Private Shared Function FindFormulaLine(ex As Exception, harness As GeneratedHarness) As Integer
            Try
                Dim trace As New StackTrace(ex, fNeedFileInfo:=True)
                For Each frame In trace.GetFrames()
                    Dim method = frame.GetMethod()
                    If method Is Nothing Then Continue For
                    If method.Name = harness.RunMethodName AndAlso
                       method.DeclaringType IsNot Nothing AndAlso
                       method.DeclaringType.FullName = harness.ModuleFullName Then
                        Dim genLine = frame.GetFileLineNumber()
                        If genLine > 0 Then
                            Dim fl = genLine - harness.FormulaStartLine + 1
                            If fl >= 1 AndAlso fl <= harness.FormulaLineCount Then Return fl
                        End If
                    End If
                Next
            Catch
                ' Best-effort only.
            End Try
            Return 0
        End Function

    End Class

End Namespace
