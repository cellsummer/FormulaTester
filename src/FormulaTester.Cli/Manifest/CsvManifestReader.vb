Imports System.Collections.Generic
Imports System.IO
Imports System.Text

Namespace Manifest

    ''' <summary>
    ''' Reads the host app's exported CSV manifest.
    ''' Columns: kind,name,type,params
    '''   kind   = input | output | function (case-insensitive)
    '''   type   = VB type name; for functions this is the return type
    '''   params = function parameters as "pname:ptype" entries separated by '|' (empty otherwise)
    ''' A header row (first cell equals "kind", case-insensitive) is optional and skipped.
    ''' </summary>
    Public NotInheritable Class CsvManifestReader

        Public Shared Function FromFile(path As String) As ApiManifest
            Return Parse(File.ReadAllText(path))
        End Function

        Public Shared Function Parse(text As String) As ApiManifest
            Dim manifest As New ApiManifest()
            Dim lineNo As Integer = 0

            For Each rawLine In SplitLines(text)
                lineNo += 1
                Dim trimmed = rawLine.Trim()
                If trimmed.Length = 0 Then Continue For

                Dim fields = ParseCsvLine(rawLine)
                Dim kindRaw = GetField(fields, 0).Trim()

                ' Skip optional header row.
                If lineNo = 1 AndAlso String.Equals(kindRaw, "kind", StringComparison.OrdinalIgnoreCase) Then
                    Continue For
                End If

                If kindRaw.Length = 0 Then Continue For

                Dim member As New MemberDef With {
                    .Kind = ParseKind(kindRaw, lineNo),
                    .Name = GetField(fields, 1).Trim(),
                    .TypeName = GetField(fields, 2).Trim()
                }

                If member.Name.Length = 0 Then
                    Throw New FormatException($"Manifest line {lineNo}: member name is empty.")
                End If
                If member.TypeName.Length = 0 Then
                    member.TypeName = "Object"
                End If

                If member.Kind = MemberKind.Function OrElse member.Kind = MemberKind.Sub Then
                    member.Parameters.AddRange(ParseParams(GetField(fields, 3)))
                End If

                manifest.Members.Add(member)
            Next

            Return manifest
        End Function

        Private Shared Function ParseKind(value As String, lineNo As Integer) As MemberKind
            Select Case value.Trim().ToLowerInvariant()
                Case "input" : Return MemberKind.Input
                Case "output" : Return MemberKind.Output
                Case "function", "func" : Return MemberKind.Function
                Case "sub", "action", "trigger" : Return MemberKind.Sub
                Case Else
                    Throw New FormatException($"Manifest line {lineNo}: unknown kind '{value}' (expected input/output/function/sub).")
            End Select
        End Function

        Private Shared Function ParseParams(raw As String) As IEnumerable(Of ParamDef)
            Dim result As New List(Of ParamDef)
            If String.IsNullOrWhiteSpace(raw) Then Return result

            For Each part In raw.Split("|"c)
                Dim p = part.Trim()
                If p.Length = 0 Then Continue For

                Dim name As String
                Dim typeName As String
                Dim colon = p.IndexOf(":"c)
                If colon >= 0 Then
                    name = p.Substring(0, colon).Trim()
                    typeName = p.Substring(colon + 1).Trim()
                Else
                    name = p
                    typeName = "Object"
                End If
                If typeName.Length = 0 Then typeName = "Object"
                result.Add(New ParamDef(name, typeName))
            Next
            Return result
        End Function

        ''' <summary>Splits on LF/CRLF without dropping empty fields within a line.</summary>
        Private Shared Iterator Function SplitLines(text As String) As IEnumerable(Of String)
            Using reader As New StringReader(text)
                Dim line = reader.ReadLine()
                While line IsNot Nothing
                    Yield line
                    line = reader.ReadLine()
                End While
            End Using
        End Function

        Private Shared Function GetField(fields As List(Of String), index As Integer) As String
            If index < fields.Count Then Return fields(index)
            Return String.Empty
        End Function

        ''' <summary>Minimal RFC-4180-ish CSV line parser: handles double-quoted fields and escaped quotes.</summary>
        Private Shared Function ParseCsvLine(line As String) As List(Of String)
            Dim fields As New List(Of String)
            Dim sb As New StringBuilder()
            Dim inQuotes As Boolean = False
            Dim i As Integer = 0

            While i < line.Length
                Dim c = line(i)
                If inQuotes Then
                    If c = """"c Then
                        If i + 1 < line.Length AndAlso line(i + 1) = """"c Then
                            sb.Append(""""c)
                            i += 1
                        Else
                            inQuotes = False
                        End If
                    Else
                        sb.Append(c)
                    End If
                Else
                    Select Case c
                        Case """"c
                            inQuotes = True
                        Case ","c
                            fields.Add(sb.ToString())
                            sb.Clear()
                        Case Else
                            sb.Append(c)
                    End Select
                End If
                i += 1
            End While

            fields.Add(sb.ToString())
            Return fields
        End Function

    End Class

End Namespace
