Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports FormulaTester.Config

<TestClass>
Public Class SuiteTests

    <TestMethod>
    Public Sub Suite_Parses_Cases_With_Names()
        Dim json = "
        {
          ""manifest"": ""api.csv"",
          ""defaults"": { ""inputs"": { ""A"": 1 } },
          ""tests"": [
            { ""name"": ""first"",  ""formula"": ""a.vbfx"", ""expect"": { ""R"": 1 } },
            {                       ""formula"": ""b.vbfx"" }
          ]
        }"
        Dim suite = SuiteReader.Parse(json)

        Assert.AreEqual("api.csv", suite.ManifestPath)
        Assert.AreEqual(2, suite.Cases.Count)
        Assert.AreEqual("first", suite.Cases(0).Name)
        ' Unnamed case falls back to its formula path.
        Assert.AreEqual("b.vbfx", suite.Cases(1).Name)
    End Sub

    <TestMethod>
    Public Sub Suite_Merges_Defaults_With_Case_Overrides()
        Dim json = "
        {
          ""defaults"": { ""inputs"": { ""A"": 1, ""B"": 2 }, ""functions"": { ""F"": [9] } },
          ""tests"": [
            { ""formula"": ""a.vbfx"", ""inputs"": { ""B"": 20, ""C"": 3 } }
          ]
        }"
        Dim suite = SuiteReader.Parse(json)
        Dim cfg = suite.Cases(0).Config

        ' A from defaults, B overridden by case, C added by case.
        Assert.AreEqual(1, cfg.Inputs("A").GetInt32())
        Assert.AreEqual(20, cfg.Inputs("B").GetInt32())
        Assert.AreEqual(3, cfg.Inputs("C").GetInt32())
        ' Function default carried through.
        Assert.AreEqual(1, cfg.Functions("F").Count)
    End Sub

    <TestMethod>
    Public Sub Suite_Requires_Tests_Array()
        Assert.ThrowsException(Of FormatException)(
            Sub() SuiteReader.Parse("{ ""manifest"": ""api.csv"" }"))
    End Sub

End Class
