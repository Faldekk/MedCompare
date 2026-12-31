using MedCompare.Application.Models;

namespace MedCompare.Application.Repositories.Contracts;

public interface IIcdCodeRepository
{
    Task<List<IcdCodeItem>> SearchLocalizedAsync(string query,string? chapterFilter,string language,int limit=100)
        => SearchCodesAsync(query,chapterFilter,limit);
    Task<List<string>> GetLocalizedCategoriesAsync(string language) => GetCategoriesAsync();
    Task<List<IcdCodeItem>> SearchAsync(
        string query,
        string? chapterFilter,
        int limit = 100);

    Task<List<IcdCodeItem>> SearchCodesAsync(
        string query,
        string? chapterFilter,
        int limit = 100);

    Task<List<string>> GetCategoriesAsync();
}
