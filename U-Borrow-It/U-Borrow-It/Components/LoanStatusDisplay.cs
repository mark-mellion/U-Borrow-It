using Radzen;
using U_Borrow_It.Core.DTOs;

namespace U_Borrow_It.Components;

// How a loan's status is shown. Overdue isn't stored:
// it's an Active loan past its expected return date.
public static class LoanStatusDisplay
{
    public static string Label(string status, DateTime expectedReturn) => status switch
    {
        LoanStatuses.Active when expectedReturn < DateTime.Today => "Overdue",
        LoanStatuses.Requested => "Requested",
        LoanStatuses.Pending   => "Pending",
        LoanStatuses.Ready     => "Ready",
        LoanStatuses.Active    => "Active",
        LoanStatuses.Closed    => "Closed",
        LoanStatuses.Canceled  => "Canceled",
        LoanStatuses.Declined  => "Declined",
        _ => status
    };

    public static BadgeStyle Style(string label) => label switch
    {
        "Overdue"   => BadgeStyle.Danger,
        "Requested" => BadgeStyle.Secondary,
        "Pending"   => BadgeStyle.Warning,
        "Ready"     => BadgeStyle.Info,
        "Active"    => BadgeStyle.Success,
        _ => BadgeStyle.Light
    };

    // For Pending loans, how far the contract has got, worded for the viewer.
    // Returns null for any other status (Ready already means both have signed).
    public static (string Text, BadgeStyle Style)? ContractStage(
        string status, bool lenderSigned, bool isBorrower)
    {
        if (status != LoanStatuses.Pending)
        {
            return null;
        }

        if (!lenderSigned)
        {
            return isBorrower ? ("Awaiting contract", BadgeStyle.Light) : ("Contract not sent", BadgeStyle.Light);
        }

        return isBorrower ? ("Needs your signature", BadgeStyle.Info) : ("Awaiting signature", BadgeStyle.Info);
    }
}