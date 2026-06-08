Imports System.Collections.Generic
Imports System.Text.Json

Namespace Config

    ''' <summary>
    ''' A parsed JSON test config. Raw JSON values are kept as <see cref="JsonElement"/> and
    ''' converted to each member's manifest type later (see ValueConverter).
    ''' </summary>
    Public NotInheritable Class TestConfig
        ''' <summary>Path to the formula file (CLI flag overrides this).</summary>
        Public Property FormulaPath As String

        ''' <summary>Path to the CSV manifest (CLI flag overrides this).</summary>
        Public Property ManifestPath As String

        ''' <summary>Mock input values, keyed by input name.</summary>
        Public Property Inputs As New Dictionary(Of String, JsonElement)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>
        ''' Sequenced function return values, keyed by function name.
        ''' A scalar in the config is normalized to a single-element list here.
        ''' </summary>
        Public Property Functions As New Dictionary(Of String, List(Of JsonElement))(StringComparer.OrdinalIgnoreCase)

        ''' <summary>Expected output values to assert against, keyed by output name.</summary>
        Public Property Expect As New Dictionary(Of String, JsonElement)(StringComparer.OrdinalIgnoreCase)

        ''' <summary>True when the config supplied an "expect" block (otherwise we just report).</summary>
        Public Property HasExpect As Boolean

        ''' <summary>Compiler option overrides (defaults applied in HarnessGenerator when unset).</summary>
        Public Property OptionStrict As String
        Public Property OptionExplicit As String
        Public Property OptionInfer As String
        Public Property [Imports] As List(Of String) = Nothing
    End Class

End Namespace
