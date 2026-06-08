Imports System.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports FormulaTester.Analysis
Imports FormulaTester.Config
Imports FormulaTester.Manifest

<TestClass>
Public Class AnalysisTests

    Private Shared Function Manifest() As ApiManifest
        Return CsvManifestReader.Parse(
            "input,MyInput,Double," & vbLf &
            "input,Unused,Double," & vbLf &
            "output,Result,Double," & vbLf &
            "function,Factor,Double," & vbLf &
            "sub,RunProcess,,path:String" & vbLf)
    End Function

    <TestMethod>
    Public Sub Analyze_Detects_Referenced_Members()
        Dim formula = "Result = MyInput * Factor()" & vbLf & "RunProcess(""go.bat"")"
        Dim report = ReferenceAnalyzer.Analyze(Manifest(), formula, New TestConfig())

        CollectionAssert.Contains(report.Inputs, "MyInput")
        CollectionAssert.DoesNotContain(report.Inputs, "Unused")
        CollectionAssert.Contains(report.Outputs, "Result")
        CollectionAssert.Contains(report.Functions, "Factor")
        CollectionAssert.Contains(report.Subs, "RunProcess")
    End Sub

    <TestMethod>
    Public Sub Analyze_Flags_Unknown_Identifiers()
        ' "Bogus" is not in the manifest and isn't a framework symbol.
        Dim formula = "Result = MyInput + Bogus"
        Dim report = ReferenceAnalyzer.Analyze(Manifest(), formula, New TestConfig())

        CollectionAssert.Contains(report.Unknown, "Bogus")
        CollectionAssert.Contains(report.Inputs, "MyInput")
    End Sub

    <TestMethod>
    Public Sub Analyze_Excludes_Local_Variables()
        ' A local declared with Dim must not be reported as unknown or as a manifest member.
        Dim formula = "Dim temp As Double = MyInput * 2" & vbLf & "Result = temp"
        Dim report = ReferenceAnalyzer.Analyze(Manifest(), formula, New TestConfig())

        CollectionAssert.DoesNotContain(report.Unknown, "temp")
        CollectionAssert.Contains(report.Inputs, "MyInput")
        CollectionAssert.Contains(report.Outputs, "Result")
    End Sub

End Class
