using DrugCompare.Infrastructure;
using DrugCompare.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class UserSettingsTests
{
    [TestMethod]
    public async Task Save_RoundTripsAndOverridesOnlyOllamaConfiguration()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"clinicdaddy-settings-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "user-settings.json");
        try
        {
            var store = new UserSettingsStore(path);
            await store.SaveAsync(new(false, "http://localhost:11434", "example:8b", 60));
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "original-db",
                ["Rag:Ollama:Model"] = "old-model"
            }).AddJsonFile(path, optional: false).Build();
            using var configLifetime = (IDisposable)config;
            Assert.AreEqual("original-db", config.GetConnectionString("DefaultConnection"));
            Assert.AreEqual("example:8b", config["Rag:Ollama:Model"]);
            Assert.AreEqual("False", config["Rag:Ollama:Enabled"]);
            Assert.AreEqual("http://localhost:11434/", config["Rag:Ollama:Endpoint"]);
            var vm = new SettingsViewModel(config, store);
            Assert.IsFalse(vm.Enabled);
            Assert.AreEqual("60", vm.TimeoutSeconds);
            Assert.AreEqual(1, Directory.GetFiles(directory).Length);
        }
        finally { if (File.Exists(path)) File.Delete(path); if (Directory.Exists(directory)) Directory.Delete(directory); }
    }

    [DataTestMethod]
    [DataRow("file:///C:/test", "qwen3:8b", 180)]
    [DataRow("http://user:password@localhost:11434/", "qwen3:8b", 180)]
    [DataRow("http://localhost:11434/?secret=x", "qwen3:8b", 180)]
    [DataRow("http://localhost:11434/", "", 180)]
    [DataRow("http://localhost:11434/", "two words", 180)]
    [DataRow("http://localhost:11434/", "qwen3:8b", 29)]
    [DataRow("http://localhost:11434/", "qwen3:8b", 601)]
    public void InvalidSettings_AreRejected(string endpoint, string model, int timeout)
        => Assert.ThrowsException<ArgumentException>(() => new OllamaUserSettings(true, endpoint, model, timeout).Validate());

    [TestMethod]
    public async Task InvalidSave_PreservesPreviousFile_AndReportsValidationError()
    {
        var path = Path.Combine(Path.GetTempPath(), $"clinicdaddy-settings-{Guid.NewGuid():N}.json");
        try
        {
            var store = new UserSettingsStore(path);
            await store.SaveAsync(new(true, "http://localhost:11434/", "qwen3:8b", 180));
            var original = await File.ReadAllTextAsync(path);
            var vm = new SettingsViewModel(new ConfigurationBuilder().Build(), store) { TimeoutSeconds = "abc" };
            await vm.SaveCommand.ExecuteAsync(null);
            StringAssert.Contains(vm.Status, "liczbą całkowitą");
            Assert.AreEqual(original, await File.ReadAllTextAsync(path));
            vm.TimeoutSeconds = "60";
            vm.Model = "new:8b";
            await vm.SaveCommand.ExecuteAsync(null);
            StringAssert.Contains(vm.Status, "Zapisano ustawienia");
            StringAssert.Contains(await File.ReadAllTextAsync(path), "new:8b");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [TestMethod]
    public async Task SaveFailure_IsReportedWithoutEscapingCommand()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"clinicdaddy-settings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var vm = new SettingsViewModel(new ConfigurationBuilder().Build(), new UserSettingsStore(directory));
            await vm.SaveCommand.ExecuteAsync(null);
            StringAssert.Contains(vm.Status, "Nie udało się zapisać");
            Assert.AreEqual(0, Directory.GetFiles(directory).Length);
        }
        finally { Directory.Delete(directory); }
    }
}
