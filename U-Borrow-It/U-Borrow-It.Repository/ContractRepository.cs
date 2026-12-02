using Microsoft.Data.SqlClient;
using U_Borrow_It.Core.DTOs;
using U_Borrow_It.Core.Interfaces;

namespace U_Borrow_It.Repository;

public class ContractRepository : IContractRepository
{
    private readonly string _connectionString;

    public ContractRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    // Returns the templates that are currently offered, in name order
    public async Task<List<ContractTemplate>> GetTemplatesAsync()
    {
        const string sql = @"
            SELECT ContractTemplateID, Name, Body
            FROM dbo.ContractTemplate
            WHERE Active = 1
            ORDER BY Name;";

        var templates = new List<ContractTemplate>();
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            templates.Add(new ContractTemplate
            {
                ContractTemplateID = reader.GetGuid(0),
                Name               = reader.GetString(1),
                Body               = reader.GetString(2)
            });
        }
        return templates;
    }

    public async Task<LoanContract?> GetForLoanAsync(Guid loanId, Guid accountId)
    {
        const string sql = @"
            SELECT l.LoanID,
                   l.Status,
                   l.LenderID,
                   l.BorrowerAccountID,
                   CONCAT_WS(' ', lender.FirstName, lender.LastName) AS LenderName,
                   CONCAT_WS(' ', borrower.FirstName, borrower.LastName) AS BorrowerName,
                   items.ItemTitles,
                   collateral.CollateralItemTitles,
                   l.DateOfLoan,
                   l.DateOfExpectedReturn,
                   l.RentalPrice,
                   l.ReturnConditionRequirements,
                   l.LateReturnPenalty,
                   l.LossPenalty,
                   c.ContractID,
                   c.Verbiage,
                   c.LenderSignature,
                   c.LenderSignedDate,
                   c.BorrowerSignature,
                   c.BorrowerSignedDate
            FROM dbo.Loan l
            JOIN dbo.Account lender ON lender.AccountID = l.LenderID
            JOIN dbo.Account borrower ON borrower.AccountID = l.BorrowerAccountID
            LEFT JOIN dbo.[Contract] c ON c.ContractID = l.ContractID
            CROSS APPLY (
                SELECT STRING_AGG(li.Title, ', ') WITHIN GROUP (ORDER BY li.Title) AS ItemTitles
                FROM dbo.Loan_LentItem lli
                JOIN dbo.LentItem li ON li.LentItemID = lli.LentItemID
                WHERE lli.LoanID = l.LoanID) items
            CROSS APPLY (
                SELECT STRING_AGG(ci.Title, ', ') WITHIN GROUP (ORDER BY ci.Title) AS CollateralItemTitles
                FROM dbo.Loan_CollateralItem lci
                JOIN dbo.LentItem ci ON ci.LentItemID = lci.LentItemID
                WHERE lci.LoanID = l.LoanID) collateral
            WHERE l.LoanID = @LoanID
              AND (l.LenderID = @AccountID OR l.BorrowerAccountID = @AccountID);";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@LoanID", loanId);
        cmd.Parameters.AddWithValue("@AccountID", accountId);
        await using var reader = await cmd.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new LoanContract
        {
            LoanID                      = reader.GetGuid(0),
            LoanStatus                  = reader.GetString(1),
            LenderID                    = reader.GetGuid(2),
            BorrowerAccountID           = reader.GetGuid(3),
            LenderName                  = reader.GetString(4),
            BorrowerName                = reader.GetString(5),
            ItemTitles                  = reader.IsDBNull(6) ? "" : reader.GetString(6),
            CollateralItemTitles        = reader.IsDBNull(7) ? "" : reader.GetString(7),
            DateOfLoan                  = reader.GetDateTime(8),
            DateOfExpectedReturn        = reader.GetDateTime(9),
            RentalPrice                 = reader.IsDBNull(10) ? null : reader.GetDecimal(10),
            ReturnConditionRequirements = reader.IsDBNull(11) ? null : reader.GetString(11),
            LateReturnPenalty           = reader.IsDBNull(12) ? null : reader.GetString(12),
            LossPenalty                 = reader.IsDBNull(13) ? null : reader.GetString(13),
            ContractID                  = reader.IsDBNull(14) ? null : reader.GetGuid(14),
            Verbiage                    = reader.IsDBNull(15) ? null : reader.GetString(15),
            LenderSignature             = reader.IsDBNull(16) ? null : reader.GetString(16),
            LenderSignedDate            = reader.IsDBNull(17) ? null : reader.GetDateTime(17),
            BorrowerSignature           = reader.IsDBNull(18) ? null : reader.GetString(18),
            BorrowerSignedDate          = reader.IsDBNull(19) ? null : reader.GetDateTime(19)
        };
    }

    public async Task<bool> CreateAndSignAsLenderAsync(
        Guid loanId, Guid lenderId, Guid templateId, string verbiage, string signature)
    {
        const string insertContractSql = @"
            INSERT INTO dbo.[Contract] (Verbiage, ContractTemplateID, LenderSignature, LenderSignedDate)
            OUTPUT inserted.ContractID
            VALUES (@Verbiage, @ContractTemplateID, @LenderSignature, GETUTCDATE());";

        const string linkLoanSql = @"
            UPDATE dbo.Loan
            SET ContractID = @ContractID
            WHERE LoanID = @LoanID
              AND LenderID = @LenderID
              AND Status = @Pending
              AND ContractID IS NULL;";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var transaction = conn.BeginTransaction();

        Guid contractId;
        await using (var insertCmd = new SqlCommand(insertContractSql, conn, transaction))
        {
            insertCmd.Parameters.AddWithValue("@Verbiage", verbiage.Trim());
            insertCmd.Parameters.AddWithValue("@ContractTemplateID", templateId);
            insertCmd.Parameters.AddWithValue("@LenderSignature", signature.Trim());
            contractId = (Guid)(await insertCmd.ExecuteScalarAsync())!;
        }

        await using (var linkCmd = new SqlCommand(linkLoanSql, conn, transaction))
        {
            linkCmd.Parameters.AddWithValue("@ContractID", contractId);
            linkCmd.Parameters.AddWithValue("@LoanID", loanId);
            linkCmd.Parameters.AddWithValue("@LenderID", lenderId);
            linkCmd.Parameters.AddWithValue("@Pending", LoanStatuses.Pending);

            if (await linkCmd.ExecuteNonQueryAsync() == 0)
            {
                await transaction.RollbackAsync();
                return false;
            }
        }

        await transaction.CommitAsync();
        return true;
    }

    public async Task<bool> SignAsBorrowerAsync(Guid loanId, Guid borrowerId, string signature)
    {
        const string signSql = @"
            UPDATE c
            SET BorrowerSignature = @BorrowerSignature,
                BorrowerSignedDate = GETUTCDATE()
            FROM dbo.[Contract] c
            JOIN dbo.Loan l ON l.ContractID = c.ContractID
            WHERE l.LoanID = @LoanID
              AND l.BorrowerAccountID = @BorrowerID
              AND l.Status = @Pending
              AND c.LenderSignature IS NOT NULL
              AND c.BorrowerSignature IS NULL;";

        const string activateSql = @"
            UPDATE dbo.Loan
            SET Status = @Active
            WHERE LoanID = @LoanID
              AND BorrowerAccountID = @BorrowerID
              AND Status = @Pending;";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var transaction = conn.BeginTransaction();

        await using (var signCmd = new SqlCommand(signSql, conn, transaction))
        {
            signCmd.Parameters.AddWithValue("@BorrowerSignature", signature.Trim());
            signCmd.Parameters.AddWithValue("@LoanID", loanId);
            signCmd.Parameters.AddWithValue("@BorrowerID", borrowerId);
            signCmd.Parameters.AddWithValue("@Pending", LoanStatuses.Pending);

            if (await signCmd.ExecuteNonQueryAsync() == 0)
            {
                await transaction.RollbackAsync();
                return false;
            }
        }

        await using (var activateCmd = new SqlCommand(activateSql, conn, transaction))
        {
            activateCmd.Parameters.AddWithValue("@Active", LoanStatuses.Active);
            activateCmd.Parameters.AddWithValue("@LoanID", loanId);
            activateCmd.Parameters.AddWithValue("@BorrowerID", borrowerId);
            activateCmd.Parameters.AddWithValue("@Pending", LoanStatuses.Pending);

            if (await activateCmd.ExecuteNonQueryAsync() == 0)
            {
                await transaction.RollbackAsync();
                return false;
            }
        }

        await transaction.CommitAsync();
        return true;
    }
}