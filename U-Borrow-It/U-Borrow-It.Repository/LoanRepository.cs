using Microsoft.Data.SqlClient;
using U_Borrow_It.Core.DTOs;
using U_Borrow_It.Core.Interfaces;

namespace U_Borrow_It.Repository;

// Handles finding borrowers, listing available items, and creating loans.
public class LoanRepository : ILoanRepository
{
    private readonly string _connectionString;

    public LoanRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    // Finds an active registered user by exact email address
    // May add other ways to find clients, maybe similar to Venmo
    public async Task<BorrowerAccount?> FindBorrowerByEmailAsync(string email)
    {
        const string sql = @"
            SELECT a.AccountID, CONCAT_WS(' ', a.FirstName, a.LastName)
            FROM dbo.Account a
            JOIN dbo.AspNetUsers u ON u.Id = a.IdentityUserID
            WHERE u.NormalizedEmail = @NormalizedEmail
              AND a.Active = 1;";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@NormalizedEmail", email.Trim().ToUpperInvariant());

        await using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return new BorrowerAccount
            {
                AccountID = reader.GetGuid(0),
                Name = reader.GetString(1)
            };
        }
        return null;
    }

    // Returns the lender's active items that aren't on a loan
    // whose status reserves them (Pending or Active).
    public async Task<List<LentItem>> GetAvailableItemsAsync(Guid lenderId)
    {
        const string sql = @"
            SELECT li.LentItemID, li.Title, li.[Description], li.AccountID, li.DateAdded, li.Active
            FROM dbo.LentItem li
            WHERE li.AccountID = @LenderID
              AND li.Active = 1
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_LentItem lli
                  JOIN dbo.Loan l ON l.LoanID = lli.LoanID
                  JOIN dbo.LoanStatus s ON s.Name = l.Status
                  WHERE lli.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1)
              AND NOT EXISTS (
                SELECT 1
                FROM dbo.Loan_CollateralItem lci
                JOIN dbo.Loan l ON l.LoanID = lci.LoanID
                JOIN dbo.LoanStatus s ON s.Name = l.Status
                WHERE lci.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1
                )
            ORDER BY li.Title;";

        var items = new List<LentItem>();
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@LenderID", lenderId);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new LentItem
            {
                LentItemID  = reader.GetGuid(0),
                Title       = reader.GetString(1),
                Description = reader.IsDBNull(2) ? "" : reader.GetString(2),
                AccountID   = reader.GetGuid(3),
                DateAdded   = reader.GetDateTime(4),
                Active      = reader.GetBoolean(5)
            });
        }
        return items;
    }

    // Returns the borrower's active items marked as available for collateral.
    // Only includes items owned by the specified account.
    // Results are ordered alphabetically by title.
    public async Task<List<LentItem>> GetAvailableCollateralAsync(Guid borrowerId)
    {

const string sql = @"
    SELECT li.LentItemID, li.Title, li.[Description],
           li.AccountID, li.DateAdded, li.Active,
           li.AvailableAsCollateral
    FROM dbo.LentItem li
    WHERE li.AccountID = @BorrowerID
      AND li.Active = 1
      AND li.AvailableAsCollateral = 1
      AND NOT EXISTS (
          SELECT 1
          FROM dbo.Loan_CollateralItem lci
          JOIN dbo.Loan l ON l.LoanID = lci.LoanID
          JOIN dbo.LoanStatus s ON s.Name = l.Status
          WHERE lci.LentItemID = li.LentItemID
            AND s.ReservesItems = 1
      )
      AND NOT EXISTS (
          SELECT 1
          FROM dbo.Loan_LentItem lli
          JOIN dbo.Loan l ON l.LoanID = lli.LoanID
          JOIN dbo.LoanStatus s ON s.Name = l.Status
          WHERE lli.LentItemID = li.LentItemID
            AND s.ReservesItems = 1
      )
    ORDER BY li.Title;";

        var items = new List<LentItem>();

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@BorrowerID", borrowerId);

        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            items.Add(new LentItem
            {
                LentItemID = reader.GetGuid(0),
                Title = reader.GetString(1),
                Description = reader.IsDBNull(2) ? "" : reader.GetString(2),
                AccountID = reader.GetGuid(3),
                DateAdded = reader.GetDateTime(4),
                Active = reader.GetBoolean(5),
                AvailableAsCollateral = reader.GetBoolean(6)
            });
        }

        return items;
    }


    // Creates the loan and links its items in a single transaction.
    public async Task<Guid?> CreateAsync(Guid lenderId, NewLoan loan)
    {
        const string insertLoanSql = @"
            INSERT INTO dbo.Loan (LenderID, BorrowerAccountID, DateOfLoan, DateOfExpectedReturn,
                                  RentalPrice, ReturnConditionRequirements, LateReturnPenalty, LossPenalty, Status)
            OUTPUT inserted.LoanID
            VALUES (@LenderID, @BorrowerAccountID, @DateOfLoan, @DateOfExpectedReturn,
                    @RentalPrice, @ReturnConditionRequirements, @LateReturnPenalty, @LossPenalty,
                    @Status);";

        const string insertItemSql = @"
            INSERT INTO dbo.Loan_LentItem (LoanID, LentItemID)
            SELECT @LoanID, li.LentItemID
            FROM dbo.LentItem li WITH (UPDLOCK, HOLDLOCK)
            WHERE li.LentItemID = @LentItemID
              AND li.AccountID = @LenderID
              AND li.Active = 1
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_LentItem lli
                  JOIN dbo.Loan l ON l.LoanID = lli.LoanID
                  JOIN dbo.LoanStatus s ON s.Name = l.Status
                  WHERE lli.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1)
            AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_CollateralItem lci
                  JOIN dbo.Loan l ON l.LoanID = lci.LoanID
                  JOIN dbo.LoanStatus s ON s.Name = l.Status
                  WHERE lci.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1
                )";
        // Checks item belongs to the borrow, is active and marked as available. 
        // is not currently being used as collat, or as an item to lend.
        const string insertCollateralSql = @"
            INSERT INTO dbo.Loan_CollateralItem (LoanID, LentItemID)
            SELECT @LoanID, li.LentItemID
            FROM dbo.LentItem li WITH (UPDLOCK, HOLDLOCK)
            WHERE li.LentItemID = @CollateralItemID
            AND li.AccountID = @BorrowerAccountID
            AND li.Active = 1
            AND li.AvailableAsCollateral = 1
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.Loan_CollateralItem lci
                JOIN dbo.Loan l ON l.LoanID = lci.LoanID
                JOIN dbo.LoanStatus s ON s.Name = l.Status
                WHERE lci.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1
            )
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.Loan_LentItem lli
                JOIN dbo.Loan l ON l.LoanID = lli.LoanID
                JOIN dbo.LoanStatus s ON s.Name = l.Status
                WHERE lli.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1
            );";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var transaction = conn.BeginTransaction();

        Guid loanId;
        await using (var loanCmd = new SqlCommand(insertLoanSql, conn, transaction))
        {
            loanCmd.Parameters.AddWithValue("@LenderID", lenderId);
            loanCmd.Parameters.AddWithValue("@BorrowerAccountID", loan.BorrowerAccountID);
            loanCmd.Parameters.AddWithValue("@DateOfLoan", loan.DateOfLoan);
            loanCmd.Parameters.AddWithValue("@DateOfExpectedReturn", loan.DateOfExpectedReturn);
            loanCmd.Parameters.AddWithValue("@RentalPrice", (object?)loan.RentalPrice ?? DBNull.Value);
            loanCmd.Parameters.AddWithValue("@ReturnConditionRequirements", ToDbValue(loan.ReturnConditionRequirements));
            loanCmd.Parameters.AddWithValue("@LateReturnPenalty", ToDbValue(loan.LateReturnPenalty));
            loanCmd.Parameters.AddWithValue("@LossPenalty", ToDbValue(loan.LossPenalty));
            loanCmd.Parameters.AddWithValue("@Status", LoanStatuses.Pending);

            loanId = (Guid)(await loanCmd.ExecuteScalarAsync())!;
        }

        foreach (var lentItemId in loan.LentItemIDs)
        {
            await using var itemCmd = new SqlCommand(insertItemSql, conn, transaction);
            itemCmd.Parameters.AddWithValue("@LoanID", loanId);
            itemCmd.Parameters.AddWithValue("@LentItemID", lentItemId);
            itemCmd.Parameters.AddWithValue("@LenderID", lenderId);

            // If no rows, it means one of the checks failed for an item
            int rowsAffected = await itemCmd.ExecuteNonQueryAsync();
            if (rowsAffected == 0)
            {
                await transaction.RollbackAsync();
                return null;
            }
        }


        // Associates the borrower's selected collateral with the new loan.
        // Rejects the proposal if any collateral item is unavailable.
        foreach (var collateralItemId in loan.CollateralItemIDs.Distinct())
        {
            await using var collateralCmd =
                new SqlCommand(insertCollateralSql, conn, transaction);

            collateralCmd.Parameters.AddWithValue("@LoanID", loanId);
            collateralCmd.Parameters.AddWithValue("@CollateralItemID", collateralItemId);
            collateralCmd.Parameters.AddWithValue(
                "@BorrowerAccountID", loan.BorrowerAccountID);

            int rowsAffected = await collateralCmd.ExecuteNonQueryAsync();

            if (rowsAffected == 0)
            {
                await transaction.RollbackAsync();
                return null;
            }
        }


        await transaction.CommitAsync();
        return loanId;
    }

    // Trims text and turns blank values into NULL.
    private static object ToDbValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? DBNull.Value : value.Trim();
    }

    // Returns the lender's pending and active loans with the
    // borrower's name and item titles, soonest due first.
    public async Task<List<ActiveLoan>> GetActiveLoansAsync(Guid lenderId)
    {
        const string sql = @"
            SELECT l.LoanID,
                   CONCAT_WS(' ', a.FirstName, a.LastName) AS BorrowerName,
                   items.ItemTitles,
                   l.DateOfLoan,
                   l.DateOfExpectedReturn,
                   l.Status,
                   CAST(CASE WHEN c.LenderSignature IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS LenderSigned                   
            FROM dbo.Loan l
            JOIN dbo.Account a ON a.AccountID = l.BorrowerAccountID
            JOIN dbo.LoanStatus s ON s.Name = l.Status
            LEFT JOIN dbo.[Contract] c ON c.ContractID = l.ContractID            
            CROSS APPLY (
                SELECT STRING_AGG(li.Title, ', ') WITHIN GROUP (ORDER BY li.Title) AS ItemTitles
                FROM dbo.Loan_LentItem lli
                JOIN dbo.LentItem li ON li.LentItemID = lli.LentItemID
                WHERE lli.LoanID = l.LoanID) items
            WHERE l.LenderID = @LenderID
              AND (s.ReservesItems = 1 OR l.Status = @Requested)
            ORDER BY l.DateOfExpectedReturn;";

        var loans = new List<ActiveLoan>();
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@LenderID", lenderId);
        cmd.Parameters.AddWithValue("@Requested", LoanStatuses.Requested);        
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            loans.Add(new ActiveLoan
            {
                LoanID               = reader.GetGuid(0),
                BorrowerName         = reader.GetString(1),
                ItemTitles           = reader.IsDBNull(2) ? "" : reader.GetString(2),
                DateOfLoan           = reader.GetDateTime(3),
                DateOfExpectedReturn = reader.GetDateTime(4),
                Status               = reader.GetString(5),
                LenderSigned         = reader.GetBoolean(6)
            });
        }
        return loans;
    }

    public async Task<List<ActiveLoan>> GetBorrowedLoansAsync(Guid borrowerId)
    {
        const string sql = @"
            SELECT l.LoanID,
                   CONCAT_WS(' ', lender.FirstName, lender.LastName) AS LenderName,
                   items.ItemTitles,
                   l.DateOfLoan,
                   l.DateOfExpectedReturn,
                   l.Status,
                   CAST(CASE WHEN c.LenderSignature IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS LenderSigned                   
            FROM dbo.Loan l
            JOIN dbo.Account lender ON lender.AccountID = l.LenderID
            JOIN dbo.LoanStatus s ON s.Name = l.Status
            LEFT JOIN dbo.[Contract] c ON c.ContractID = l.ContractID
            CROSS APPLY (
                SELECT STRING_AGG(li.Title, ', ') WITHIN GROUP (ORDER BY li.Title) AS ItemTitles
                FROM dbo.Loan_LentItem lli
                JOIN dbo.LentItem li ON li.LentItemID = lli.LentItemID
                WHERE lli.LoanID = l.LoanID) items
            WHERE l.BorrowerAccountID = @BorrowerID
              AND (s.ReservesItems = 1
                   OR l.Status = @Requested
                   OR (l.Status = @Declined AND l.DateOfExpectedReturn >= CAST(GETDATE() AS DATE)))
            ORDER BY l.DateOfExpectedReturn;";

        var loans = new List<ActiveLoan>();
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@BorrowerID", borrowerId);
        cmd.Parameters.AddWithValue("@Requested", LoanStatuses.Requested);
        cmd.Parameters.AddWithValue("@Declined", LoanStatuses.Declined);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            loans.Add(new ActiveLoan
            {
                LoanID               = reader.GetGuid(0),
                LenderName           = reader.GetString(1),
                ItemTitles           = reader.IsDBNull(2) ? "" : reader.GetString(2),
                DateOfLoan           = reader.GetDateTime(3),
                DateOfExpectedReturn = reader.GetDateTime(4),
                Status               = reader.GetString(5),
                LenderSigned         = reader.GetBoolean(6)
            });
        }
        return loans;
    }
    
    public async Task<bool> ActivateAsync(Guid loanId, Guid lenderId)
    {
        const string sql = @"
            UPDATE l
            SET Status = @Active
            FROM dbo.Loan l
            JOIN dbo.[Contract] c ON c.ContractID = l.ContractID
            WHERE l.LoanID = @LoanID
              AND l.LenderID = @LenderID
              AND l.Status = @Ready
              AND c.LenderSignature IS NOT NULL
              AND c.BorrowerSignature IS NOT NULL;";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Active", LoanStatuses.Active);
        cmd.Parameters.AddWithValue("@LoanID", loanId);
        cmd.Parameters.AddWithValue("@LenderID", lenderId);
        cmd.Parameters.AddWithValue("@Ready", LoanStatuses.Ready);
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    // The lender cancels a loan that hasn't started yet (Pending or Ready).
    public async Task<bool> CancelAsync(Guid loanId, Guid lenderId)
    {
        const string sql = @"
            UPDATE dbo.Loan
            SET Status = @Canceled
            WHERE LoanID = @LoanID
              AND LenderID = @LenderID
              AND Status IN (@Pending, @Ready);";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Canceled", LoanStatuses.Canceled);
        cmd.Parameters.AddWithValue("@LoanID", loanId);
        cmd.Parameters.AddWithValue("@LenderID", lenderId);
        cmd.Parameters.AddWithValue("@Pending", LoanStatuses.Pending);
        cmd.Parameters.AddWithValue("@Ready", LoanStatuses.Ready);
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    // Closes an active loan and records how it came back.
    public async Task<bool> CloseAsync(Guid loanId, Guid lenderId, LoanReturn loanReturn)
    {
        const string sql = @"
            UPDATE dbo.Loan
            SET Status = @Closed,
                DateReturned = @DateReturned,
                ReturnConditionsMet = @ConditionsMet,
                ReturnedDamaged = @Damaged,
                ReturnNotes = @Notes
            WHERE LoanID = @LoanID
              AND LenderID = @LenderID
              AND Status = @Active;";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Closed", LoanStatuses.Closed);
        cmd.Parameters.AddWithValue("@Active", LoanStatuses.Active);
        cmd.Parameters.AddWithValue("@DateReturned", loanReturn.DateReturned);
        cmd.Parameters.AddWithValue("@ConditionsMet", (object?)loanReturn.ConditionsMet ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Damaged", loanReturn.Damaged);
        cmd.Parameters.AddWithValue("@Notes", ToDbValue(loanReturn.Notes));
        cmd.Parameters.AddWithValue("@LoanID", loanId);
        cmd.Parameters.AddWithValue("@LenderID", lenderId);
        int rowsAffected = await cmd.ExecuteNonQueryAsync();
        return rowsAffected > 0;
    }

    private async Task<bool> ChangeStatusAsync(
        Guid loanId, Guid lenderId, string fromStatus, string toStatus)
    {
        const string sql = @"
            UPDATE dbo.Loan
            SET Status = @ToStatus
            WHERE LoanID = @LoanID
              AND LenderID = @LenderID
              AND Status = @FromStatus;";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@ToStatus", toStatus);
        cmd.Parameters.AddWithValue("@LoanID", loanId);
        cmd.Parameters.AddWithValue("@LenderID", lenderId);
        cmd.Parameters.AddWithValue("@FromStatus", fromStatus);
        int rowsAffected = await cmd.ExecuteNonQueryAsync();
        return rowsAffected > 0;
    }

    // Returns every detail of one loan, including the borrower's
    // name and item titles. Only finds loans the lender made.
    public async Task<LoanDetails?> GetDetailsAsync(Guid loanId, Guid lenderId)
    {
        const string sql = @"
            SELECT l.LoanID,
                   l.Status,
                   CONCAT_WS(' ', a.FirstName, a.LastName) AS BorrowerName,
                   items.ItemTitles,
                   l.DateOfLoan,
                   l.DateOfExpectedReturn,
                   l.DateReturned,
                   l.RentalPrice,
                   l.ReturnConditionRequirements,
                   l.LateReturnPenalty,
                   l.LossPenalty,
                   l.ReturnConditionsMet,
                   l.ReturnedDamaged,
                   l.ReturnNotes,
                    (
                        SELECT STRING_AGG(ci.Title, ', ')
                            WITHIN GROUP (ORDER BY ci.Title)
                        FROM dbo.Loan_CollateralItem lci
                        JOIN dbo.LentItem ci
                            ON ci.LentItemID = lci.LentItemID
                        WHERE lci.LoanID = l.LoanID
                    ) AS CollateralItemTitles,
                    CAST(CASE WHEN c.LenderSignature IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS LenderSigned,
                    l.BorrowerAccountID
                    FROM dbo.Loan l
            JOIN dbo.Account a ON a.AccountID = l.BorrowerAccountID
            LEFT JOIN dbo.[Contract] c ON c.ContractID = l.ContractID
            CROSS APPLY (
                SELECT STRING_AGG(li.Title, ', ') WITHIN GROUP (ORDER BY li.Title) AS ItemTitles
                FROM dbo.Loan_LentItem lli
                JOIN dbo.LentItem li ON li.LentItemID = lli.LentItemID
                WHERE lli.LoanID = l.LoanID) items
            WHERE l.LoanID = @LoanID
              AND (l.LenderID = @LenderID OR l.BorrowerAccountID = @LenderID);";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@LoanID", loanId);
        cmd.Parameters.AddWithValue("@LenderID", lenderId);
        await using var reader = await cmd.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new LoanDetails
        {
            LoanID                      = reader.GetGuid(0),
            Status                      = reader.GetString(1),
            BorrowerName                = reader.GetString(2),
            ItemTitles                  = reader.IsDBNull(3) ? "" : reader.GetString(3),
            DateOfLoan                  = reader.GetDateTime(4),
            DateOfExpectedReturn        = reader.GetDateTime(5),
            DateReturned                = reader.IsDBNull(6) ? null : reader.GetDateTime(6),
            RentalPrice                 = reader.IsDBNull(7) ? null : reader.GetDecimal(7),
            ReturnConditionRequirements = reader.IsDBNull(8) ? null : reader.GetString(8),
            LateReturnPenalty           = reader.IsDBNull(9) ? null : reader.GetString(9),
            LossPenalty                 = reader.IsDBNull(10) ? null : reader.GetString(10),
            ReturnConditionsMet         = reader.IsDBNull(11) ? null : reader.GetBoolean(11),
            ReturnedDamaged             = reader.IsDBNull(12) ? null : reader.GetBoolean(12),
            ReturnNotes                 = reader.IsDBNull(13) ? null : reader.GetString(13),
            CollateralItemTitles        = reader.IsDBNull(14) ? "" : reader.GetString(14),
            LenderSigned                = reader.GetBoolean(15),
            BorrowerAccountID           = reader.GetGuid(16)
        };
    }

    // Returns the account's loans from either side narrowed by the filter. 
    // IsBorrower says which side the account was on
    public async Task<List<LoanHistoryEntry>> GetHistoryAsync(Guid accountId, LoanHistoryFilter filter)
    {
        const string sql = @"
            SELECT l.LoanID,
                   l.Status,
                   CAST(CASE WHEN l.BorrowerAccountID = @AccountID THEN 1 ELSE 0 END AS BIT) AS IsBorrower,
                   CASE WHEN l.BorrowerAccountID = @AccountID
                        THEN CONCAT_WS(' ', lender.FirstName, lender.LastName)
                        ELSE CONCAT_WS(' ', borrower.FirstName, borrower.LastName)
                   END AS OtherPartyName,
                   items.ItemTitles,
                   l.DateOfLoan,
                   l.DateOfExpectedReturn,
                   l.DateReturned
            FROM dbo.Loan l
            JOIN dbo.Account lender ON lender.AccountID = l.LenderID
            JOIN dbo.Account borrower ON borrower.AccountID = l.BorrowerAccountID
            CROSS APPLY (
                SELECT STRING_AGG(li.Title, ', ') WITHIN GROUP (ORDER BY li.Title) AS ItemTitles
                FROM dbo.Loan_LentItem lli
                JOIN dbo.LentItem li ON li.LentItemID = lli.LentItemID
                WHERE lli.LoanID = l.LoanID) items
            WHERE ((@IncludeLending = 1 AND l.LenderID = @AccountID)
                OR (@IncludeBorrowing = 1 AND l.BorrowerAccountID = @AccountID))
              AND (@ItemSearch IS NULL OR EXISTS (
                    SELECT 1
                    FROM dbo.Loan_LentItem lli
                    JOIN dbo.LentItem li ON li.LentItemID = lli.LentItemID
                    WHERE lli.LoanID = l.LoanID
                      AND CHARINDEX(@ItemSearch, li.Title) > 0))
              AND (@StartDate IS NULL OR l.DateOfLoan >= @StartDate)
              AND (@EndDate IS NULL OR l.DateOfLoan < DATEADD(DAY, 1, @EndDate))
              AND (@Statuses IS NULL
                   OR (l.Status <> @Active
                       AND l.Status IN (SELECT value FROM STRING_SPLIT(@Statuses, ',')))
                   OR (l.Status = @Active
                       AND l.DateOfExpectedReturn < CAST(GETDATE() AS DATE)
                       AND @Overdue IN (SELECT value FROM STRING_SPLIT(@Statuses, ',')))
                   OR (l.Status = @Active
                       AND l.DateOfExpectedReturn >= CAST(GETDATE() AS DATE)
                       AND @Active IN (SELECT value FROM STRING_SPLIT(@Statuses, ','))))
            ORDER BY l.DateOfLoan DESC;";

        var loans = new List<LoanHistoryEntry>();
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@AccountID", accountId);
        cmd.Parameters.AddWithValue("@IncludeLending", filter.IncludeLending);
        cmd.Parameters.AddWithValue("@IncludeBorrowing", filter.IncludeBorrowing);
        cmd.Parameters.AddWithValue("@ItemSearch", ToDbValue(filter.ItemSearch));
        cmd.Parameters.AddWithValue("@StartDate", (object?)filter.StartDate?.Date ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@EndDate", (object?)filter.EndDate?.Date ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Statuses",
            filter.Statuses.Count == 0 ? DBNull.Value : string.Join(",", filter.Statuses));
        cmd.Parameters.AddWithValue("@Active", LoanStatuses.Active);
        cmd.Parameters.AddWithValue("@Overdue", "Overdue"); // Shown as a status, but never stored
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            loans.Add(new LoanHistoryEntry
            {
                LoanID               = reader.GetGuid(0),
                Status               = reader.GetString(1),
                IsBorrower           = reader.GetBoolean(2),
                OtherPartyName       = reader.GetString(3),
                ItemTitles           = reader.IsDBNull(4) ? "" : reader.GetString(4),
                DateOfLoan           = reader.GetDateTime(5),
                DateOfExpectedReturn = reader.GetDateTime(6),
                DateReturned         = reader.IsDBNull(7) ? null : reader.GetDateTime(7)
            });
        }
        return loans;
    }

        // ---------- Loan requests ----------
    public async Task<ItemSearchResult> SearchBorrowableItemsAsync(
        Guid borrowerId, string? search, int skip, int take)
    {
        var result = new ItemSearchResult();
        if (string.IsNullOrWhiteSpace(search))
        {
            return result;
        }

        const string sql = @"
            SELECT li.LentItemID,
                   li.Title,
                   ISNULL(li.[Description], '') AS [Description],
                   CONCAT_WS(' ', owner.FirstName, owner.LastName) AS OwnerName,
                   COUNT(*) OVER() AS TotalCount
            FROM dbo.LentItem li
            JOIN dbo.Account owner ON owner.AccountID = li.AccountID
            WHERE li.Active = 1
              AND owner.Active = 1
              AND li.AccountID <> @BorrowerID
              AND CHARINDEX(@Search, li.Title) > 0
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_LentItem lli
                  JOIN dbo.Loan l ON l.LoanID = lli.LoanID
                  JOIN dbo.LoanStatus s ON s.Name = l.Status
                  WHERE lli.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1)
            ORDER BY li.Title, li.LentItemID
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@BorrowerID", borrowerId);
        cmd.Parameters.AddWithValue("@Search", search.Trim());
        cmd.Parameters.AddWithValue("@Skip", skip);
        cmd.Parameters.AddWithValue("@Take", take);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result.Items.Add(new BorrowableItem
            {
                LentItemID  = reader.GetGuid(0),
                Title       = reader.GetString(1),
                Description = reader.GetString(2),
                OwnerName   = reader.GetString(3)
            });
            result.TotalCount = reader.GetInt32(4);
        }
        return result;
    }

    public async Task<Guid?> RequestAsync(Guid borrowerId, Guid lentItemId, LoanTerms terms)
    {
        // INSERT ... SELECT only inserts a row if the item passes every check.
        // The lender is whoever owns the item.
        const string insertLoanSql = @"
            INSERT INTO dbo.Loan (LenderID, BorrowerAccountID, DateOfLoan, DateOfExpectedReturn,
                                  RentalPrice, ReturnConditionRequirements, LateReturnPenalty, LossPenalty,
                                  Status)
            OUTPUT inserted.LoanID
            SELECT li.AccountID, @BorrowerID, @DateOfLoan, @DateOfExpectedReturn,
                   @RentalPrice, @ReturnConditionRequirements, @LateReturnPenalty, @LossPenalty,
                   @Requested
            FROM dbo.LentItem li
            WHERE li.LentItemID = @LentItemID
              AND li.Active = 1
              AND li.AccountID <> @BorrowerID
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_LentItem lli
                  JOIN dbo.Loan l ON l.LoanID = lli.LoanID
                  JOIN dbo.LoanStatus s ON s.Name = l.Status
                  WHERE lli.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1)
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_LentItem lli
                  JOIN dbo.Loan l ON l.LoanID = lli.LoanID
                  WHERE lli.LentItemID = li.LentItemID
                    AND l.BorrowerAccountID = @BorrowerID
                    AND l.Status = @Requested);";

        const string insertItemSql = @"
            INSERT INTO dbo.Loan_LentItem (LoanID, LentItemID)
            VALUES (@LoanID, @LentItemID);";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var transaction = conn.BeginTransaction();

        Guid loanId;
        await using (var loanCmd = new SqlCommand(insertLoanSql, conn, transaction))
        {
            loanCmd.Parameters.AddWithValue("@BorrowerID", borrowerId);
            loanCmd.Parameters.AddWithValue("@LentItemID", lentItemId);
            loanCmd.Parameters.AddWithValue("@Requested", LoanStatuses.Requested);
            AddTermsParameters(loanCmd, terms);

            var newId = await loanCmd.ExecuteScalarAsync();
            if (newId == null)
            {
                await transaction.RollbackAsync();
                return null;
            }
            loanId = (Guid)newId;
        }

        await using (var itemCmd = new SqlCommand(insertItemSql, conn, transaction))
        {
            itemCmd.Parameters.AddWithValue("@LoanID", loanId);
            itemCmd.Parameters.AddWithValue("@LentItemID", lentItemId);
            await itemCmd.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        return loanId;
    }

    // The lender approves a request with their final terms and any collateral,
    // in one transaction (Requested -> Pending)
    public async Task<bool> ApproveRequestAsync(Guid loanId, Guid lenderId, LoanTerms terms)
    {
        const string approveSql = @"
            UPDATE dbo.Loan
            SET Status = @Pending,
                DateOfLoan = @DateOfLoan,
                DateOfExpectedReturn = @DateOfExpectedReturn,
                RentalPrice = @RentalPrice,
                ReturnConditionRequirements = @ReturnConditionRequirements,
                LateReturnPenalty = @LateReturnPenalty,
                LossPenalty = @LossPenalty
            WHERE LoanID = @LoanID
              AND LenderID = @LenderID
              AND Status = @Requested
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_LentItem mine
                  JOIN dbo.LentItem li ON li.LentItemID = mine.LentItemID
                  WHERE mine.LoanID = @LoanID
                    AND li.Active = 0)
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_LentItem mine
                  JOIN dbo.Loan_LentItem other
                       ON other.LentItemID = mine.LentItemID
                      AND other.LoanID <> mine.LoanID
                  JOIN dbo.Loan ol ON ol.LoanID = other.LoanID
                  JOIN dbo.LoanStatus s ON s.Name = ol.Status
                  WHERE mine.LoanID = @LoanID
                    AND s.ReservesItems = 1);";

        const string insertCollateralSql = @"
            INSERT INTO dbo.Loan_CollateralItem (LoanID, LentItemID)
            SELECT @LoanID, li.LentItemID
            FROM dbo.LentItem li WITH (UPDLOCK, HOLDLOCK)
            JOIN dbo.Loan thisLoan ON thisLoan.LoanID = @LoanID
            WHERE li.LentItemID = @CollateralItemID
              AND li.AccountID = thisLoan.BorrowerAccountID
              AND li.Active = 1
              AND li.AvailableAsCollateral = 1
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_CollateralItem lci
                  JOIN dbo.Loan l ON l.LoanID = lci.LoanID
                  JOIN dbo.LoanStatus s ON s.Name = l.Status
                  WHERE lci.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1)
              AND NOT EXISTS (
                  SELECT 1
                  FROM dbo.Loan_LentItem lli
                  JOIN dbo.Loan l ON l.LoanID = lli.LoanID
                  JOIN dbo.LoanStatus s ON s.Name = l.Status
                  WHERE lli.LentItemID = li.LentItemID
                    AND s.ReservesItems = 1);";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var transaction = conn.BeginTransaction();

        await using (var approveCmd = new SqlCommand(approveSql, conn, transaction))
        {
            approveCmd.Parameters.AddWithValue("@LoanID", loanId);
            approveCmd.Parameters.AddWithValue("@LenderID", lenderId);
            approveCmd.Parameters.AddWithValue("@Pending", LoanStatuses.Pending);
            approveCmd.Parameters.AddWithValue("@Requested", LoanStatuses.Requested);
            AddTermsParameters(approveCmd, terms);

            if (await approveCmd.ExecuteNonQueryAsync() == 0)
            {
                await transaction.RollbackAsync();
                return false;
            }
        }

        foreach (var collateralItemId in terms.CollateralItemIDs.Distinct())
        {
            await using var collateralCmd = new SqlCommand(insertCollateralSql, conn, transaction);
            collateralCmd.Parameters.AddWithValue("@LoanID", loanId);
            collateralCmd.Parameters.AddWithValue("@CollateralItemID", collateralItemId);

            if (await collateralCmd.ExecuteNonQueryAsync() == 0)
            {
                await transaction.RollbackAsync();
                return false;
            }
        }

        await transaction.CommitAsync();
        return true;
    }

    // The lender declines a request (Requested -> Declined)
    public Task<bool> DeclineRequestAsync(Guid loanId, Guid lenderId) =>
        ChangeStatusAsync(loanId, lenderId, LoanStatuses.Requested, LoanStatuses.Declined);

    // The borrower withdraws their own request (Requested -> Canceled)
    public async Task<bool> WithdrawRequestAsync(Guid loanId, Guid borrowerId)
    {
        const string sql = @"
            UPDATE dbo.Loan
            SET Status = @Canceled
            WHERE LoanID = @LoanID
              AND BorrowerAccountID = @BorrowerID
              AND Status = @Requested;";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Canceled", LoanStatuses.Canceled);
        cmd.Parameters.AddWithValue("@LoanID", loanId);
        cmd.Parameters.AddWithValue("@BorrowerID", borrowerId);
        cmd.Parameters.AddWithValue("@Requested", LoanStatuses.Requested);
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    // Adds the six loan-term parameters shared by requesting and approving
    private static void AddTermsParameters(SqlCommand cmd, LoanTerms terms)
    {
        cmd.Parameters.AddWithValue("@DateOfLoan", terms.DateOfLoan);
        cmd.Parameters.AddWithValue("@DateOfExpectedReturn", terms.DateOfExpectedReturn);
        cmd.Parameters.AddWithValue("@RentalPrice", (object?)terms.RentalPrice ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ReturnConditionRequirements", ToDbValue(terms.ReturnConditionRequirements));
        cmd.Parameters.AddWithValue("@LateReturnPenalty", ToDbValue(terms.LateReturnPenalty));
        cmd.Parameters.AddWithValue("@LossPenalty", ToDbValue(terms.LossPenalty));
    }
}