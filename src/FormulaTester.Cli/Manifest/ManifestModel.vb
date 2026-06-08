Imports System.Collections.Generic
Imports System.Linq

Namespace Manifest

    ''' <summary>Kind of an API member declared in the manifest.</summary>
    Public Enum MemberKind
        Input
        Output
        [Function]
        ''' <summary>A void trigger (e.g. launches a process); mocked to record + trace its calls.</summary>
        [Sub]
    End Enum

    ''' <summary>A single function parameter (name + VB type).</summary>
    Public NotInheritable Class ParamDef
        Public Property Name As String
        Public Property TypeName As String

        Public Sub New(name As String, typeName As String)
            Me.Name = name
            Me.TypeName = typeName
        End Sub
    End Class

    ''' <summary>One member of the formula API surface (input, output, or function).</summary>
    Public NotInheritable Class MemberDef
        Public Property Kind As MemberKind
        Public Property Name As String
        ''' <summary>VB type; for functions this is the return type.</summary>
        Public Property TypeName As String
        Public Property Parameters As New List(Of ParamDef)
    End Class

    ''' <summary>The parsed manifest: the complete API surface available to a formula.</summary>
    Public NotInheritable Class ApiManifest
        Public Property Members As New List(Of MemberDef)

        Public Function Inputs() As IEnumerable(Of MemberDef)
            Return Members.Where(Function(m) m.Kind = MemberKind.Input)
        End Function

        Public Function Outputs() As IEnumerable(Of MemberDef)
            Return Members.Where(Function(m) m.Kind = MemberKind.Output)
        End Function

        Public Function Functions() As IEnumerable(Of MemberDef)
            Return Members.Where(Function(m) m.Kind = MemberKind.Function)
        End Function

        Public Function Subs() As IEnumerable(Of MemberDef)
            Return Members.Where(Function(m) m.Kind = MemberKind.Sub)
        End Function
    End Class

End Namespace
