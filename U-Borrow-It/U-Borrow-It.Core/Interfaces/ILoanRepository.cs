using U_Borrow_It.Core.DTOs;

namespace U_Borrow_It.Core.Interfaces;

public interface ILoanRepository
{
    Task<BorrowerAccount?> FindBorrowerByEmailAsync(string email);
    Task<List<LentItem>> GetAvailableItemsAsync(Guid lenderId);

    // Returns the new LoanID, or null if any item is unavailable
    // or doesn't belong to the lender.
    Task<Guid?> CreateAsync(Guid lenderId, NewLoan loan);
    Task<List<ActiveLoan>> GetActiveLoansAsync(Guid lenderId);
    // Pending and active loans where this account is the borrower, soonest due first.
    Task<List<ActiveLoan>> GetBorrowedLoansAsync(Guid borrowerId);
    
    Task<bool> ActivateAsync(Guid loanId, Guid lenderId);
    Task<bool> CancelAsync(Guid loanId, Guid lenderId);
    Task<bool> CloseAsync(Guid loanId, Guid lenderId, LoanReturn loanReturn);

    Task<List<LentItem>> GetAvailableCollateralAsync(Guid borrowerId);
    Task<LoanDetails?> GetDetailsAsync(Guid loanId, Guid lenderId);
    Task<List<LoanHistoryEntry>> GetHistoryAsync(Guid lenderId);
}