namespace LacVietGenealogy.Core.Entities;

/// <summary>Loại giao dịch tài chính: phiếu thu hoặc phiếu chi.</summary>
public enum FinancialTransactionType
{
    Income = 1,
    Expense = 2
}

/// <summary>Trạng thái phiếu. Chỉ phiếu Completed được tính vào số dư quỹ.</summary>
public enum FinancialTransactionStatus
{
    Draft = 0,
    Pending = 1,
    Completed = 2,
    Cancelled = 3
}

public enum PaymentMethod
{
    Cash = 0,
    BankTransfer = 1
}

/// <summary>Đơn vị tính nghĩa vụ của đợt thu: theo suất đinh (từng người) hoặc theo hộ.</summary>
public enum ContributionTargetType
{
    Person = 0,
    Household = 1
}

public enum ContributionCampaignStatus
{
    Open = 0,
    Closed = 1
}

public enum ContributionPledgeStatus
{
    Unpaid = 0,
    Partial = 1,
    Paid = 2,
    Exempt = 3
}
