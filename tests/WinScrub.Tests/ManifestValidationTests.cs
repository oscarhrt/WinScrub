namespace WinScrub.Tests;

using System;
using System.Collections.Generic;
using WinScrub.Core.Manifest;

[TestClass]
public sealed class ManifestValidationTests
{
    private const string MinimalValid = @"{
      ""schemaVersion"": 1,
      ""items"": [
        {
          ""id"": ""sample-item"",
          ""titleKey"": ""Item.sample.Title"",
          ""descriptionKey"": ""Item.sample.Description"",
          ""risk"": ""safe"",
          ""defaultSelected"": true,
          ""requiresAdmin"": false,
          ""handler"": ""files"",
          ""parameters"": { ""locations"": [ { ""path"": ""%TEMP%\\Sample"" } ] }
        }
      ]
    }";

    private static ManifestValidationException LoadFails(string json)
    {
        try
        {
            ManifestLoader.Load(json);
        }
        catch (ManifestValidationException ex)
        {
            return ex;
        }

        Assert.Fail("Expected a ManifestValidationException.");
        throw new InvalidOperationException();
    }

    [TestMethod]
    public void ValidDocument_Loads()
    {
        var manifest = ManifestLoader.Load(MinimalValid);

        Assert.AreEqual(1, manifest.Items.Count);
        Assert.AreEqual("sample-item", manifest.Items[0].Id);
    }

    [TestMethod]
    public void InvalidJson_Throws()
    {
        var error = LoadFails("{ not json");

        Assert.IsTrue(error.Message.Contains("not valid JSON", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void UnknownSchemaVersion_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2"));

        Assert.IsTrue(error.Message.Contains("schemaVersion", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void UnknownRootProperty_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("\"schemaVersion\": 1,", "\"schemaVersion\": 1, \"extra\": true,"));

        Assert.IsTrue(error.Message.Contains("extra", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void UnknownItemProperty_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("\"requiresAdmin\": false,", "\"requiresAdmin\": false, \"surprise\": 1,"));

        Assert.IsTrue(error.Message.Contains("surprise", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void DuplicateId_Throws()
    {
        const string item = @"{""id"":""sample-item"",""titleKey"":""Item.sample.Title"",""descriptionKey"":""Item.sample.Description"",""risk"":""safe"",""defaultSelected"":true,""requiresAdmin"":false,""handler"":""files"",""parameters"":{""locations"":[{""path"":""%TEMP%\\Sample""}]}}";
        var json = "{\"schemaVersion\":1,\"items\":[" + item + "," + item + "]}";

        var error = LoadFails(json);

        Assert.IsTrue(error.Message.Contains("duplicate id", StringComparison.OrdinalIgnoreCase), error.Message);
    }

    [TestMethod]
    public void NonKebabId_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("\"sample-item\"", "\"Sample Item\""));

        Assert.IsTrue(error.Message.Contains("lower-kebab-case", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void UnknownRisk_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("\"risk\": \"safe\"", "\"risk\": \"dangerous\""));

        Assert.IsTrue(error.Message.Contains("dangerous", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void UnknownHandler_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("\"handler\": \"files\"", "\"handler\": \"magic\""));

        Assert.IsTrue(error.Message.Contains("magic", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void DefaultSelectedOnNonSafeItem_Throws()
    {
        var json = MinimalValid
            .Replace("\"risk\": \"safe\"", "\"risk\": \"caution\"")
            .Replace("\"defaultSelected\": true", "\"defaultSelected\": true");

        var error = LoadFails(json);

        Assert.IsTrue(error.Message.Contains("only safe items", StringComparison.OrdinalIgnoreCase), error.Message);
    }

    [TestMethod]
    public void EmptyItems_Throws()
    {
        var error = LoadFails("{\"schemaVersion\":1,\"items\":[]}");

        Assert.IsTrue(error.Message.Contains("must not be empty", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void FilesHandler_MissingLocations_Throws()
    {
        var json = MinimalValid.Replace("\"parameters\": { \"locations\": [ { \"path\": \"%TEMP%\\\\Sample\" } ] }", "\"parameters\": {}");

        var error = LoadFails(json);

        Assert.IsTrue(error.Message.Contains("locations", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void FilesHandler_PathOutsideAllowedTemplate_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("%TEMP%\\\\Sample", "C:\\\\Windows\\\\Temp"));

        Assert.IsTrue(error.Message.Contains("allowed", StringComparison.OrdinalIgnoreCase) || error.Message.Contains("VARIABLE", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void FilesHandler_PathTraversal_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("%TEMP%\\\\Sample", "%TEMP%\\\\..\\\\Windows"));

        Assert.IsTrue(error.Message.Contains("'..'", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void FilesHandler_DeleteRootWithPatterns_Throws()
    {
        var json = MinimalValid.Replace(
            "{ \"path\": \"%TEMP%\\\\Sample\" }",
            "{ \"path\": \"%TEMP%\\\\Sample\", \"deleteRoot\": true, \"patterns\": [\"*.tmp\"] }");

        var error = LoadFails(json);

        Assert.IsTrue(error.Message.Contains("deleteRoot", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void BrowserCache_UnknownProvider_Throws()
    {
        var json = MinimalValid
            .Replace("\"handler\": \"files\"", "\"handler\": \"browserCache\"")
            .Replace("\"parameters\": { \"locations\": [ { \"path\": \"%TEMP%\\\\Sample\" } ] }",
                "\"parameters\": { \"providers\": [\"safari\"], \"target\": \"cache\" }");

        var error = LoadFails(json);

        Assert.IsTrue(error.Message.Contains("safari", StringComparison.Ordinal), error.Message);
    }

    [TestMethod]
    public void MissingTitleKey_Throws()
    {
        var error = LoadFails(MinimalValid.Replace("\"titleKey\": \"Item.sample.Title\",", ""));

        Assert.IsTrue(error.Message.Contains("titleKey", StringComparison.Ordinal), error.Message);
    }
}
