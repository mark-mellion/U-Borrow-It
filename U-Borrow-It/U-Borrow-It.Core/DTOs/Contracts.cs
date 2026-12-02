namespace U_Borrow_It.Core.DTOs;

public class ContractTemplate
{
    public Guid ContractTemplateID { get; set; }
    public string Name { get; set; } = "";
    public string Body { get; set; } = "";
}

public class LoanContract
{
    public Guid LoanID { get; set; }
    public string LoanStatus { get; set; } = "";
    public Guid LenderID { get; set; }
    public Guid BorrowerAccountID { get; set; }
    public string LenderName { get; set; } = "";
    public string BorrowerName { get; set; } = "";
    public string ItemTitles { get; set; } = "";
    public string CollateralItemTitles { get; set; } = "";
    public DateTime DateOfLoan { get; set; }
    public DateTime DateOfExpectedReturn { get; set; }
    public decimal? RentalPrice { get; set; }
    public string? ReturnConditionRequirements { get; set; }
    public string? LateReturnPenalty { get; set; }
    public string? LossPenalty { get; set; }

    public Guid? ContractID { get; set; }
    public string? Verbiage { get; set; }
    public string? LenderSignature { get; set; }
    public DateTime? LenderSignedDate { get; set; }
    public string? BorrowerSignature { get; set; }
    public DateTime? BorrowerSignedDate { get; set; }
}