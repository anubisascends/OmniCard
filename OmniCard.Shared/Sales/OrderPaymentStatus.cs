namespace OmniCard.Shared.Sales;

/// <summary>How far a sale is paid: nothing yet, part of it (an open tab) or all of it.</summary>
public enum OrderPaymentStatus { Unpaid, PartiallyPaid, Paid }
