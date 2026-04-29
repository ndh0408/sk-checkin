using System.Linq.Expressions;
using SKCheckin.Domain.Common;

namespace SKCheckin.Domain.Interfaces;

public interface IRepository<T> where T : BaseEntity
{
    Task<T?> GetByIdAsync(Guid id);
    Task<IEnumerable<T>> GetAllAsync();
    Task<T> AddAsync(T entity);
    Task UpdateAsync(T entity);
    Task DeleteAsync(Guid id);
    Task SoftDeleteAsync(Guid id);

    // Query methods that don't leak IQueryable
    Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate);
    Task<bool> AnyAsync(Expression<Func<T, bool>> predicate);
    Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null);
    Task<List<T>> WhereAsync(Expression<Func<T, bool>> predicate);

    /// <summary>
    /// Low-level query access. Should only be used within Infrastructure layer.
    /// Application/Domain code should prefer specific repository methods.
    /// </summary>
    IQueryable<T> Query();
    IQueryable<T> ReadOnlyQuery();
}
