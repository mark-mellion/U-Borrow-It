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
    Task<List<LoanHistoryEntry>> GetHistoryAsync(Guid accountId, LoanHistoryFilter filter);

    // Other users' active items that aren't on a pending or active loan and
    // whose title contains the search text (none of them if it's blank).
    Task<ItemSearchResult> SearchBorrowableItemsAsync(
        Guid borrowerId, string? search, int skip, int take);
    Task<Guid?> RequestAsync(Guid borrowerId, Guid lentItemId, LoanTerms terms);

    // The lender approves a request, saving their final terms and making it Pending
    Task<bool> ApproveRequestAsync(Guid loanId, Guid lenderId, LoanTerms terms);

    // The lender declines a request (Requested -> Declined).
    Task<bool> DeclineRequestAsync(Guid loanId, Guid lenderId);

    // The borrower withdraws their own request (Requested -> Canceled).
    Task<bool> WithdrawRequestAsync(Guid loanId, Guid borrowerId);
}