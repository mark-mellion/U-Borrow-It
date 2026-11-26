using U_Borrow_It.Core.DTOs;

namespace U_Borrow_It.Core.Interfaces;

public interface ILentItemRepository
{
    Task AddAsync(Guid accountId, string title, string description, bool availableAsCollateral);
    Task<List<LentItem>> GetForAccountAsync(Guid accountId);
    Task<bool> DeleteAsync(Guid lentItemId, Guid accountId);
    Task<bool> UpdateAsync(Guid lentItemId, Guid accountId, string title, string description, bool availableAsCollateral);
    Task<List<LentItem>> SearchForAccountAsync(Guid accountId, string searchText);
}