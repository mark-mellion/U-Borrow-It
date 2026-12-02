namespace U_Borrow_It.Core.DTOs;

public class NewLoan
{
    public Guid BorrowerAccountID { get; set; }
    public List<Guid> LentItemIDs { get; set; } = new();
    public List<Guid> CollateralItemIDs { get; set; } = new();
    public DateTime DateOfLoan { get; set; }
    public DateTime DateOfExpectedReturn { get; set; }
    public decimal? RentalPrice { get; set; }
    public string? ReturnConditionRequirements { get; set; }
    public string? LateReturnPenalty { get; set; }
    public string? LossPenalty { get; set; }
}

// The registered user a loan is being made to
public class BorrowerAccount
{
    public Guid AccountID { get; set; }
    public string Name { get; set; } = "";
}

// A loan that reserves its items (Pending or Active),
// for the My Lending and My Borrowing pages.
public class ActiveLoan
{
    public Guid LoanID { get; set; }
    public string BorrowerName { get; set; } = "";
    public string LenderName { get; set; } = "";
    public string ItemTitles { get; set; } = "";
    public DateTime DateOfLoan { get; set; }
    public DateTime DateOfExpectedReturn { get; set; }
    public string Status { get; set; } = "";
    public bool LenderSigned { get; set; }
}

public static class LoanStatuses
{
    public const string Pending = "Pending";
    public const string Active = "Active";
    public const string Closed = "Closed";
    public const string Canceled = "Canceled";
    public const string Requested = "Requested";
    public const string Declined = "Declined";
    public const string Ready = "Ready";
}

public class LoanDetails
{
    public Guid LoanID { get; set; }
    public string Status { get; set; } = "";
    public string BorrowerName { get; set; } = "";
    public string ItemTitles { get; set; } = "";
    public DateTime DateOfLoan { get; set; }
    public DateTime DateOfExpectedReturn { get; set; }
    public DateTime? DateReturned { get; set; }
    public decimal? RentalPrice { get; set; }
    public string? ReturnConditionRequirements { get; set; }
    public string? LateReturnPenalty { get; set; }
    public string? LossPenalty { get; set; }
    public bool? ReturnConditionsMet { get; set; }
    public bool? ReturnedDamaged { get; set; }
    public string? ReturnNotes { get; set; }
    public string CollateralItemTitles { get; set; } = "";
    public bool LenderSigned { get; set; }
    public Guid BorrowerAccountID { get; set; }
}

public class LoanReturn
{
    public DateTime DateReturned { get; set; }
    public bool? ConditionsMet { get; set; }
    public bool Damaged { get; set; }
    public string? Notes { get; set; }
}

// One row on the Loan History page, from either side of the loan.
public class LoanHistoryEntry
{
    public Guid LoanID { get; set; }
    public string Status { get; set; } = "";
    public bool IsBorrower { get; set; }
    public string OtherPartyName { get; set; } = "";
    public string ItemTitles { get; set; } = "";
    public DateTime DateOfLoan { get; set; }
    public DateTime DateOfExpectedReturn { get; set; }
    public DateTime? DateReturned { get; set; }
}

// What to include on the Loan History page
public class LoanHistoryFilter
{
    public bool IncludeLending { get; set; } = true;
    public bool IncludeBorrowing { get; set; } = true;
    public string? ItemSearch { get; set; }   // Blank means any item
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public List<string> Statuses { get; set; } = new();  // Status names or "Overdue"; empty means all
}

// The terms of a loan proposed by a borrower in a request
public class LoanTerms
{
    public DateTime DateOfLoan { get; set; }
    public DateTime DateOfExpectedReturn { get; set; }
    public decimal? RentalPrice { get; set; }
    public string? ReturnConditionRequirements { get; set; }
    public string? LateReturnPenalty { get; set; }
    public string? LossPenalty { get; set; }
    public List<Guid> CollateralItemIDs { get; set; } = new();
}

// Another user's item that can be requested, for the Find Items page
public class BorrowableItem
{
    public Guid LentItemID { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string OwnerName { get; set; } = "";
}

// One page of search results, plus how many matched in total so the page knows whether to show Previous and Next
public class ItemSearchResult
{
    public List<BorrowableItem> Items { get; set; } = new();
    public int TotalCount { get; set; }
}