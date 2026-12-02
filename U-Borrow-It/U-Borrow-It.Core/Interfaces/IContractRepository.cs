using U_Borrow_It.Core.DTOs;

namespace U_Borrow_It.Core.Interfaces;

public interface IContractRepository
{
    Task<List<ContractTemplate>> GetTemplatesAsync();
    Task<LoanContract?> GetForLoanAsync(Guid loanId, Guid accountId);
    Task<bool> CreateAndSignAsLenderAsync(
        Guid loanId, Guid lenderId, Guid templateId, string verbiage, string signature);
    Task<bool> SignAsBorrowerAsync(Guid loanId, Guid borrowerId, string signature);
}