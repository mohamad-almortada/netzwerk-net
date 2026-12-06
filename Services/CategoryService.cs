using Microsoft.EntityFrameworkCore;
using Netzwerk.Data;
using Netzwerk.DTOs;
using Netzwerk.Infrastructure;
using Netzwerk.Interfaces;
using Netzwerk.Mappers;
using Netzwerk.Model;

namespace Netzwerk.Services;

/// <summary>Kategorien sind gemeinsames Vokabular: Lesen für alle, Pflegen nur für Admins.</summary>
public class CategoryService(ApiContext db, ICurrentUser current) : ICategoryService
{
    public async Task<IEnumerable<CategoryDto>> GetCategoriesAsync() =>
        await db.Categories.AsNoTracking().OrderBy(c => c.Name).Select(Mapping.CategoryProjection).ToListAsync();

    public async Task<CategoryDto> GetCategoryAsync(int categoryId) =>
        await db.Categories.AsNoTracking().Where(c => c.Id == categoryId).Select(Mapping.CategoryProjection)
            .SingleOrDefaultAsync() ?? throw new NotFoundException();

    public async Task<CategoryDto> CreateCategoryAsync(CategoryRequest request)
    {
        RequireAdmin();
        var name = request.Name.Trim();
        if (await db.Categories.AnyAsync(c => c.Name == name)) throw new ConflictException("Kategorie existiert bereits.");

        var category = new Category { Name = name };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return new CategoryDto { Id = category.Id, Name = category.Name };
    }

    public async Task<CategoryDto> UpdateCategoryAsync(int categoryId, CategoryRequest request)
    {
        RequireAdmin();
        var category = await db.Categories.FindAsync(categoryId) ?? throw new NotFoundException();
        var name = request.Name.Trim();
        if (await db.Categories.AnyAsync(c => c.Name == name && c.Id != categoryId))
            throw new ConflictException("Kategorie existiert bereits.");

        category.Name = name;
        await db.SaveChangesAsync();
        return new CategoryDto { Id = category.Id, Name = category.Name };
    }

    public async Task DeleteCategoryAsync(int categoryId)
    {
        RequireAdmin();
        var category = await db.Categories.FindAsync(categoryId) ?? throw new NotFoundException();
        db.Categories.Remove(category);
        await db.SaveChangesAsync();
    }

    private void RequireAdmin()
    {
        if (!current.IsAdmin) throw new ForbiddenException("Nur Admins dürfen Kategorien pflegen.");
    }
}
