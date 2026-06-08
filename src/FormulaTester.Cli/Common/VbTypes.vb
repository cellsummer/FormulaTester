Imports System
Imports System.Globalization
Imports System.Text.Json

Namespace Common

    ''' <summary>Maps VB type names to CLR types and converts JSON values to those types.</summary>
    Public NotInheritable Class VbTypes

        ''' <summary>Resolves a VB type name (e.g. "Double", "Integer", "System.Boolean") to a CLR <see cref="Type"/>.</summary>
        Public Shared Function Resolve(vbTypeName As String) As Type
            If String.IsNullOrWhiteSpace(vbTypeName) Then Return GetType(Object)

            Dim name = vbTypeName.Trim()
            ' Strip trailing array markers / nullable for the simple resolver; callers use scalars.
            Select Case name.ToLowerInvariant()
                Case "double" : Return GetType(Double)
                Case "single", "float" : Return GetType(Single)
                Case "decimal" : Return GetType(Decimal)
                Case "integer", "int", "int32" : Return GetType(Integer)
                Case "long", "int64" : Return GetType(Long)
                Case "short", "int16" : Return GetType(Short)
                Case "byte" : Return GetType(Byte)
                Case "sbyte" : Return GetType(SByte)
                Case "uinteger", "uint32" : Return GetType(UInteger)
                Case "ulong", "uint64" : Return GetType(ULong)
                Case "ushort", "uint16" : Return GetType(UShort)
                Case "boolean", "bool" : Return GetType(Boolean)
                Case "string" : Return GetType(String)
                Case "char" : Return GetType(Char)
                Case "date", "datetime" : Return GetType(DateTime)
                Case "object", "" : Return GetType(Object)
            End Select

            ' Fall back to CLR type resolution for fully-qualified names.
            Dim t = Type.GetType(name, throwOnError:=False, ignoreCase:=True)
            If t IsNot Nothing Then Return t
            Return GetType(Object)
        End Function

        ''' <summary>Returns the default CLR value for a VB type (0, False, "" / Nothing).</summary>
        Public Shared Function DefaultValue(vbTypeName As String) As Object
            Dim t = Resolve(vbTypeName)
            If t.IsValueType Then Return Activator.CreateInstance(t)
            If t Is GetType(String) Then Return String.Empty
            Return Nothing
        End Function

        ''' <summary>Converts a JSON element to a value of the given VB type.</summary>
        Public Shared Function FromJson(element As JsonElement, vbTypeName As String) As Object
            Dim target = Resolve(vbTypeName)
            Return FromJson(element, target)
        End Function

        ''' <summary>Converts a JSON element to a value of the given CLR type.</summary>
        Public Shared Function FromJson(element As JsonElement, target As Type) As Object
            Select Case element.ValueKind
                Case JsonValueKind.Null, JsonValueKind.Undefined
                    If target.IsValueType Then Return Activator.CreateInstance(target)
                    Return Nothing

                Case JsonValueKind.True, JsonValueKind.False
                    Dim b = element.GetBoolean()
                    If target Is GetType(Boolean) OrElse target Is GetType(Object) Then Return b
                    Return ChangeType(b, target)

                Case JsonValueKind.Number
                    ' Preserve the most precise numeric reading, then coerce to target.
                    If target Is GetType(Object) Then Return element.GetDouble()
                    If target Is GetType(Decimal) Then Return element.GetDecimal()
                    Return ChangeType(element.GetDouble(), target)

                Case JsonValueKind.String
                    Dim s = element.GetString()
                    If target Is GetType(String) OrElse target Is GetType(Object) Then Return s
                    Return ChangeType(s, target)

                Case Else
                    ' Arrays/objects: hand back the raw JSON text for unsupported targets.
                    Return element.GetRawText()
            End Select
        End Function

        Private Shared Function ChangeType(value As Object, target As Type) As Object
            If value Is Nothing Then Return Nothing
            If target.IsInstanceOfType(value) Then Return value
            Return Convert.ChangeType(value, target, CultureInfo.InvariantCulture)
        End Function

    End Class

End Namespace
