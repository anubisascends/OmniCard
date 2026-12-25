namespace OmniCard.Web.Services.Staff;

/// <summary>What a counter PIN may be: 4–8 digits, not all one digit, not a straight run (1234, 9876).</summary>
public static class PinPolicy
{
    public const int MinLength = 4;
    public const int MaxLength = 8;

    /// <summary>A customer's kiosk PIN is 4–6 digits.</summary>
    public const int MaxCustomerLength = 6;

    /// <summary>Wrong PINs in a row before the PIN is locked for <see cref="LockFor"/>.</summary>
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);

    /// <summary>Why <paramref name="pin"/> can't be used, or null when it can.</summary>
    public static string? Problem(string? pin, int maxLength = MaxLength)
    {
        if (string.IsNullOrEmpty(pin) || pin.Length < MinLength || pin.Length > maxLength || !pin.All(char.IsAsciiDigit))
            return $"A PIN is {MinLength} to {maxLength} digits.";
        if (pin.All(c => c == pin[0]))
            return "A PIN can't be one digit repeated.";
        bool Run(int step)
        {
            for (var i = 1; i < pin.Length; i++)
                if (pin[i] - pin[i - 1] != step) return false;
            return true;
        }
        if (Run(1) || Run(-1))
            return "A PIN can't be a straight run of digits like 1234.";
        return null;
    }
}
