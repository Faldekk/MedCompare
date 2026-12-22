using System.Reflection;
using DrugCompare.Application.Models;
using DrugCompare.Application.Services.Contracts.KnowledgeBase;
using DrugCompare.Features.ChPLNavigator;
using DrugCompare.Features.ChPLNavigator.Models;
using DrugCompare.Features.ChPLNavigator.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace DrugCompare.Tests;

[TestClass]
public class ChplNavigatorStateTests
{
    [TestMethod]
    public async Task PendingSave_BlocksOtherActionsAndContextChanges_ThenCancels()
    {
        var service = new Ingestion { Pending = true };
        var vm = Create(service);
        vm.SetProductContext(new PolishDrugRegistryItem { ProductName = "Original" });
        var operation = vm.SaveToKnowledgeBaseCommand.ExecuteAsync(null);
        Assert.IsTrue(vm.IsBusy);
        Assert.IsFalse(vm.ClearCommand.CanExecute(null));
        Assert.IsFalse(vm.SelectPdfCommand.CanExecute(null));
        Assert.IsFalse(vm.ExtractAndParseCommand.CanExecute(null));
        Assert.IsFalse(vm.ExportCsvCommand.CanExecute(null));
        Assert.IsTrue(vm.CancelOperationCommand.CanExecute(null));
        await vm.SaveToKnowledgeBaseCommand.ExecuteAsync(null);
        vm.ClearCommand.Execute(null);
        vm.SetProductContext(new PolishDrugRegistryItem { ProductName = "Other" });
        Assert.AreEqual("Original", vm.SelectedProductContext!.ProductName);
        Assert.AreEqual(1, service.Calls);
        vm.CancelOperationCommand.Execute(null);
        await operation;
        StringAssert.Contains(vm.StatusMessage, "Anulowano");
        Assert.IsTrue(service.Token.IsCancellationRequested);
        Assert.IsTrue(vm.CanWork);
        Assert.IsFalse(vm.CancelOperationCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task FailedNewParse_InvalidatesPreviousDocument_AndCannotSaveIt()
    {
        var service = new Ingestion();
        var vm = Create(service);
        vm.Sections.Add(new ChplSection());
        vm.RawText = "old text";
        vm.SelectedPdfPath = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.pdf");
        await vm.ExtractAndParseCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.StatusMessage, "Nie znaleziono pliku");
        Assert.AreEqual(0, vm.Sections.Count);
        Assert.AreEqual("", vm.RawText);
        await vm.SaveToKnowledgeBaseCommand.ExecuteAsync(null);
        Assert.AreEqual(0, service.Calls);
        Assert.IsTrue(vm.CanWork);
    }

    [TestMethod]
    public async Task SaveFailure_ReleasesBusyAndRetainsDocumentForRetry()
    {
        var service = new Ingestion { Fail = true };
        var vm = Create(service);
        await vm.SaveToKnowledgeBaseCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.StatusMessage, "Brak dostępu");
        Assert.IsTrue(vm.CanWork);
        service.Fail = false;
        await vm.SaveToKnowledgeBaseCommand.ExecuteAsync(null);
        Assert.AreEqual(2, service.Calls);
        StringAssert.Contains(vm.StatusMessage, "Zapisano");
    }

    [TestMethod]
    public async Task InvalidDownloadLink_DoesNotLeaveBusyStateOrWriteDatabase()
    {
        var service = new Ingestion();
        var vm = Create(service);
        vm.SetProductContext(new PolishDrugRegistryItem { ProductName = "A", ChplUrl = "file:///C:/not-allowed.pdf" });
        await vm.DownloadAndImportChplCommand.ExecuteAsync(null);
        StringAssert.Contains(vm.StatusMessage, "HTTP");
        Assert.AreEqual(0, service.Calls);
        Assert.IsTrue(vm.CanWork);
    }

    private static ChPLNavigatorViewModel Create(Ingestion service)
    {
        var vm = new ChPLNavigatorViewModel(service, new ChplPdfDownloader());
        typeof(ChPLNavigatorViewModel).GetField("_currentDocument", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(vm, new ChplDocument { Sections = [new ChplSection { SectionNumber = "4.1", Text = "fixture" }] });
        return vm;
    }

    private sealed class Ingestion : IKnowledgeBaseIngestionService
    {
        public bool Pending { get; set; }
        public bool Fail { get; set; }
        public int Calls { get; private set; }
        public CancellationToken Token { get; private set; }
        public async Task<KnowledgeBaseIngestionResult> IngestChplDocumentAsync(ChplDocument document,
            string? localFilePath = null, string? fileHash = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            Token = cancellationToken;
            if (Pending) await Task.Delay(Timeout.Infinite, cancellationToken);
            if (Fail) throw new UnauthorizedAccessException();
            return new() { ChplDocumentId = 1, SectionsSaved = 1, ChunksSaved = 1 };
        }
    }
}
