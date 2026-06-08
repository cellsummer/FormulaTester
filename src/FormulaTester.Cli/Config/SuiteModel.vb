Imports System.Collections.Generic

Namespace Config

    ''' <summary>One named case in a suite: a display name plus its effective (merged) config.</summary>
    Public NotInheritable Class SuiteCase
        Public Property Name As String
        Public Property Config As TestConfig
    End Class

    ''' <summary>A parsed suite file: a suite-level manifest plus a list of merged cases.</summary>
    Public NotInheritable Class SuiteConfig
        ''' <summary>Suite-level manifest path (a case may still override it). May be Nothing.</summary>
        Public Property ManifestPath As String
        Public Property Cases As New List(Of SuiteCase)
    End Class

End Namespace
