Imports System.Collections.Generic
Imports System.Data
Imports System.Data.OleDb
Imports System.IO

Namespace Database

    ''' <summary>One formula row read from the Access database.</summary>
    Public NotInheritable Class FormulaRow
        Public Property Id As String
        Public Property Name As String
        Public Property Script As String
        Public Property Metadata As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
    End Class

    ''' <summary>
    ''' Reads/writes formula scripts in the original app's Access (.accdb/.mdb) database
    ''' via the ACE OLEDB provider. Windows-only at runtime; the ACE provider must be
    ''' installed and match this process's bitness.
    ''' </summary>
    Public NotInheritable Class AccessFormulaStore

        Private Shared ReadOnly Providers As String() = {
            "Microsoft.ACE.OLEDB.12.0",
            "Microsoft.ACE.OLEDB.16.0"
        }

        ''' <summary>Reads all formula rows from <paramref name="table"/>.</summary>
        Public Shared Function [Export](dbPath As String, table As String, scriptColumn As String,
                                        idColumn As String, nameColumn As String,
                                        metaColumns As IEnumerable(Of String)) As List(Of FormulaRow)
            ValidateIdentifier(table, "table")
            ValidateIdentifier(scriptColumn, "script column")
            Dim meta = If(metaColumns, Enumerable.Empty(Of String)()).ToList()

            Dim rows As New List(Of FormulaRow)
            Using conn = OpenConnection(dbPath)
                If String.IsNullOrEmpty(idColumn) Then idColumn = DetectPrimaryKey(conn, table)
                If Not String.IsNullOrEmpty(idColumn) Then ValidateIdentifier(idColumn, "id column")
                If Not String.IsNullOrEmpty(nameColumn) Then ValidateIdentifier(nameColumn, "name column")
                For Each mc In meta : ValidateIdentifier(mc, "meta column") : Next

                Using cmd As New OleDbCommand($"SELECT * FROM [{table}]", conn)
                    Using reader = cmd.ExecuteReader()
                        Dim index As Integer = 0
                        While reader.Read()
                            index += 1
                            Dim row As New FormulaRow With {
                                .Script = FieldString(reader, scriptColumn, table),
                                .Id = If(String.IsNullOrEmpty(idColumn), index.ToString(), FieldString(reader, idColumn, table))
                            }
                            row.Name = If(String.IsNullOrEmpty(nameColumn), row.Id, FieldString(reader, nameColumn, table))
                            For Each mc In meta
                                row.Metadata(mc) = FieldString(reader, mc, table)
                            Next
                            rows.Add(row)
                        End While
                    End Using
                End Using
            End Using
            Return rows
        End Function

        ''' <summary>
        ''' Writes <paramref name="script"/> to the row whose <paramref name="idColumn"/> equals
        ''' <paramref name="idValue"/>. Backs up the file first unless <paramref name="backup"/> is False.
        ''' Returns the number of rows updated (1 on success).
        ''' </summary>
        Public Shared Function Commit(dbPath As String, table As String, scriptColumn As String,
                                      idColumn As String, idValue As String, script As String,
                                      backup As Boolean) As Integer
            ValidateIdentifier(table, "table")
            ValidateIdentifier(scriptColumn, "script column")
            If String.IsNullOrEmpty(idColumn) Then
                Throw New InvalidOperationException(
                    "No id column for commit. Pass --id-column (the table has no detectable primary key).")
            End If
            ValidateIdentifier(idColumn, "id column")

            If backup Then BackupDatabase(dbPath)

            Using conn = OpenConnection(dbPath)
                Using tx = conn.BeginTransaction()
                    ' Identifiers are bracketed + validated; values are parameterized (positional ?).
                    Dim sql = $"UPDATE [{table}] SET [{scriptColumn}] = ? WHERE [{idColumn}] = ?"
                    Using cmd As New OleDbCommand(sql, conn, tx)
                        cmd.Parameters.AddWithValue("@script", If(CObj(script), DBNull.Value))
                        cmd.Parameters.AddWithValue("@id", CoerceId(idValue))
                        Dim affected = cmd.ExecuteNonQuery()
                        If affected = 0 Then
                            tx.Rollback()
                            Throw New InvalidOperationException(
                                $"No row in [{table}] where [{idColumn}] = {idValue}; nothing committed.")
                        End If
                        tx.Commit()
                        Return affected
                    End Using
                End Using
            End Using
        End Function

        ''' <summary>Copies the database to a timestamped .bak alongside it; returns the backup path.</summary>
        Public Shared Function BackupDatabase(dbPath As String) As String
            If Not File.Exists(dbPath) Then Throw New FileNotFoundException(Nothing, dbPath)
            Dim stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss")
            Dim backupPath = $"{dbPath}.bak_{stamp}"
            File.Copy(dbPath, backupPath, overwrite:=False)
            Return backupPath
        End Function

        ''' <summary>Returns the table's primary-key column, or Nothing if it has none.</summary>
        Public Shared Function GetPrimaryKey(dbPath As String, table As String) As String
            ValidateIdentifier(table, "table")
            Using conn = OpenConnection(dbPath)
                Return DetectPrimaryKey(conn, table)
            End Using
        End Function

        ' -- internals ----------------------------------------------------------

        Private Shared Function OpenConnection(dbPath As String) As OleDbConnection
            If Not File.Exists(dbPath) Then Throw New FileNotFoundException(Nothing, dbPath)
            Dim lastError As Exception = Nothing
            For Each provider In Providers
                Try
                    Dim conn As New OleDbConnection($"Provider={provider};Data Source={dbPath};")
                    conn.Open()
                    Return conn
                Catch ex As Exception
                    lastError = ex
                End Try
            Next
            Throw New InvalidOperationException(
                "Could not open the Access database. Install the Microsoft Access Database Engine " &
                "(ACE OLEDB provider) matching this process's bitness (x64). " &
                $"Last provider error: {lastError?.Message}", lastError)
        End Function

        Private Shared Function DetectPrimaryKey(conn As OleDbConnection, table As String) As String
            Dim schema = conn.GetOleDbSchemaTable(OleDbSchemaGuid.Primary_Keys, New Object() {Nothing, Nothing, table})
            If schema IsNot Nothing AndAlso schema.Rows.Count > 0 Then
                Return Convert.ToString(schema.Rows(0)("COLUMN_NAME"))
            End If
            Return Nothing
        End Function

        Private Shared Function FieldString(reader As OleDbDataReader, columnName As String, table As String) As String
            Dim ordinal As Integer
            Try
                ordinal = reader.GetOrdinal(columnName)
            Catch ex As IndexOutOfRangeException
                Throw New InvalidOperationException($"Column [{columnName}] not found in table [{table}].")
            End Try
            If reader.IsDBNull(ordinal) Then Return String.Empty
            Return Convert.ToString(reader.GetValue(ordinal))
        End Function

        ''' <summary>Access PK is often an AutoNumber; bind numeric ids as Long, otherwise as text.</summary>
        Private Shared Function CoerceId(idValue As String) As Object
            Dim asLong As Long
            If Long.TryParse(idValue, asLong) Then Return asLong
            Return idValue
        End Function

        Private Shared Sub ValidateIdentifier(name As String, role As String)
            If String.IsNullOrWhiteSpace(name) OrElse name.Contains("]"c) OrElse name.Contains("["c) Then
                Throw New ArgumentException($"Invalid {role} name: '{name}'.")
            End If
        End Sub

    End Class

End Namespace
