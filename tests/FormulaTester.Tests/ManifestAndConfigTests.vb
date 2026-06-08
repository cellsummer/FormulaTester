Imports System.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports FormulaTester.Config
Imports FormulaTester.Manifest

<TestClass>
Public Class ManifestAndConfigTests

    <TestMethod>
    Public Sub Csv_Parses_Kinds_Types_And_Params()
        Dim csv =
            "kind,name,type,params" & vbLf &
            "input,MyInput,Double," & vbLf &
            "output,Result,Double," & vbLf &
            "function,Scale,Double,value:Double|times:Integer" & vbLf

        Dim m = CsvManifestReader.Parse(csv)

        Assert.AreEqual(1, m.Inputs().Count())
        Assert.AreEqual(1, m.Outputs().Count())
        Assert.AreEqual(1, m.Functions().Count())

        Dim scale = m.Functions().Single()
        Assert.AreEqual("Scale", scale.Name)
        Assert.AreEqual("Double", scale.TypeName)
        Assert.AreEqual(2, scale.Parameters.Count)
        Assert.AreEqual("value", scale.Parameters(0).Name)
        Assert.AreEqual("Double", scale.Parameters(0).TypeName)
        Assert.AreEqual("Integer", scale.Parameters(1).TypeName)
    End Sub

    <TestMethod>
    Public Sub Csv_Handles_Quoted_Fields()
        Dim csv = "function,Join,String,""a:String|b:String""" & vbLf
        Dim m = CsvManifestReader.Parse(csv)
        Dim f = m.Functions().Single()
        Assert.AreEqual(2, f.Parameters.Count)
    End Sub

    <TestMethod>
    Public Sub Csv_Header_Is_Optional()
        Dim withoutHeader = "input,X,Double," & vbLf
        Dim m = CsvManifestReader.Parse(withoutHeader)
        Assert.AreEqual(1, m.Inputs().Count())
        Assert.AreEqual("X", m.Inputs().Single().Name)
    End Sub

    <TestMethod>
    Public Sub Config_Normalizes_Scalar_Function_To_Sequence()
        Dim json = "{ ""functions"": { ""Factor"": 2.0, ""Scale"": [1, 2, 3] } }"
        Dim cfg = ConfigReader.Parse(json)

        Assert.AreEqual(1, cfg.Functions("Factor").Count)
        Assert.AreEqual(3, cfg.Functions("Scale").Count)
    End Sub

    <TestMethod>
    Public Sub Config_Detects_Expect_Block()
        Dim withExpect = ConfigReader.Parse("{ ""expect"": { ""R"": 1 } }")
        Dim without = ConfigReader.Parse("{ ""inputs"": { ""A"": 1 } }")
        Assert.IsTrue(withExpect.HasExpect)
        Assert.IsFalse(without.HasExpect)
    End Sub

    <TestMethod>
    Public Sub Config_Reads_Imports_Option()
        Dim json = "{ ""options"": { ""optionStrict"": ""On"", ""imports"": [""System"", ""System.Text""] } }"
        Dim cfg = ConfigReader.Parse(json)
        Assert.AreEqual("On", cfg.OptionStrict)
        Assert.AreEqual(2, cfg.[Imports].Count)
        Assert.AreEqual("System.Text", cfg.[Imports](1))
    End Sub

End Class
