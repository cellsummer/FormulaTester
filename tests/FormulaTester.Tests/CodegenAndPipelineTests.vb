Imports System.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports FormulaTester.Codegen
Imports FormulaTester.Compilation
Imports FormulaTester.Config
Imports FormulaTester.Manifest
Imports FormulaTester.Reporting

<TestClass>
Public Class CodegenAndPipelineTests

    Private Shared Function SampleManifest() As ApiManifest
        Return CsvManifestReader.Parse(
            "kind,name,type,params" & vbLf &
            "input,MyInput,Double," & vbLf &
            "output,Result,Double," & vbLf &
            "output,Status,String," & vbLf &
            "function,Factor,Double," & vbLf)
    End Function

    <TestMethod>
    Public Sub Generator_Records_Accurate_FormulaStartLine()
        Dim m = SampleManifest()
        Dim formula = "Result = MyInput * Factor()" & vbLf & "Status = ""x"""
        Dim h = HarnessGenerator.Generate(m, formula, New TestConfig())

        Dim lines = h.Source.Replace(vbCrLf, vbLf).Split(ChrW(10))
        ' Line at FormulaStartLine (1-based) must be the first formula line.
        Assert.AreEqual("Result = MyInput * Factor()", lines(h.FormulaStartLine - 1))
        Assert.AreEqual(2, h.FormulaLineCount)
    End Sub

    <TestMethod>
    Public Sub Pipeline_Runs_Formula_And_Reads_Outputs()
        Dim m = SampleManifest()
        Dim cfg = ConfigReader.Parse(
            "{ ""inputs"": { ""MyInput"": 3 }, ""functions"": { ""Factor"": [2.0, 5.0] } }")
        Dim h = HarnessGenerator.Generate(m, "Result = MyInput * Factor()", cfg)

        Dim compiled = VbCompiler.Compile(h)
        Assert.IsTrue(compiled.Success, String.Join(" ; ", compiled.Errors.Select(Function(e) e.Message)))

        Dim run = FormulaRunner.Run(compiled.Assembly, h, m, cfg)
        Assert.IsTrue(run.Success)
        Assert.AreEqual(6.0, CDbl(run.Outputs("Result")), 0.000001)
    End Sub

    <TestMethod>
    Public Sub Sequenced_Returns_Clamp_To_Last()
        Dim m = SampleManifest()
        Dim cfg = ConfigReader.Parse("{ ""functions"": { ""Factor"": [1.0, 2.0, 3.0] } }")
        ' Call Factor four times; last call should clamp to 3.0.
        Dim formula = "Result = Factor() : Result = Factor() : Result = Factor() : Result = Factor()"
        Dim h = HarnessGenerator.Generate(m, formula, cfg)
        Dim compiled = VbCompiler.Compile(h)
        Assert.IsTrue(compiled.Success)
        Dim run = FormulaRunner.Run(compiled.Assembly, h, m, cfg)
        Assert.AreEqual(3.0, CDbl(run.Outputs("Result")), 0.000001)
    End Sub

    <TestMethod>
    Public Sub Compile_Error_Maps_To_Formula_Line()
        Dim m = SampleManifest()
        Dim formula = "Result = MyInput" & vbLf & "Result = Bogus + 1"
        Dim h = HarnessGenerator.Generate(m, formula, New TestConfig())
        Dim compiled = VbCompiler.Compile(h)

        Assert.IsFalse(compiled.Success)
        Dim err = compiled.Errors.First()
        Assert.AreEqual(2, err.FormulaLine)
    End Sub

    <TestMethod>
    Public Sub Trigger_Sub_Calls_Are_Recorded_With_Args_In_Order()
        Dim m = CsvManifestReader.Parse(
            "input,MyInput,Double," & vbLf &
            "sub,RunProcess,,path:String" & vbLf &
            "sub,SendAlert,,message:String|level:Integer" & vbLf)
        Dim cfg = ConfigReader.Parse("{ ""inputs"": { ""MyInput"": 1 } }")
        Dim formula = "SendAlert(""hi"", 2)" & vbLf & "RunProcess(""go.bat"")"

        Dim h = HarnessGenerator.Generate(m, formula, cfg)
        Dim compiled = VbCompiler.Compile(h)
        Assert.IsTrue(compiled.Success, String.Join(" ; ", compiled.Errors.Select(Function(e) e.Message)))

        Dim run = FormulaRunner.Run(compiled.Assembly, h, m, cfg)
        Assert.IsTrue(run.Success)
        Assert.AreEqual(2, run.TriggerCalls.Count)
        Assert.AreEqual("SendAlert(""hi"", 2)", run.TriggerCalls(0))
        Assert.AreEqual("RunProcess(""go.bat"")", run.TriggerCalls(1))
    End Sub

    <TestMethod>
    Public Sub ValuesMatch_Uses_Float_Tolerance()
        Assert.IsTrue(ResultReporter.ValuesMatch(0.3, 0.1 + 0.2))
        Assert.IsFalse(ResultReporter.ValuesMatch(1.0, 2.0))
        Assert.IsTrue(ResultReporter.ValuesMatch("a", "a"))
        Assert.IsFalse(ResultReporter.ValuesMatch("a", "b"))
    End Sub

End Class
