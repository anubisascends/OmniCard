namespace OmniCard.Shared.Kiosk;

/// <summary>Admin settings for the customer kiosk (<c>kiosk-settings.json</c> in the data directory).</summary>
public sealed class KioskSettings
{
    public const int MinIdleTimeoutMinutes = 2;
    public const int MaxIdleTimeoutMinutes = 240;
    public const int MaxWelcomeMessageLength = 300;

    /// <summary>When off, enrolled kiosks show a "closed" screen and take no new sessions.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The storage locations whose cards customers can browse. Empty = nothing to browse.</summary>
    public List<int> LocationIds { get; set; } = [];

    /// <summary>A browsing session with no activity for this long is released (its holds freed).</summary>
    public int IdleTimeoutMinutes { get; set; } = 15;

    /// <summary>Show market prices to customers.</summary>
    public bool ShowPrices { get; set; } = true;

    /// <summary>Show customers the cards on the Buy List.</summary>
    public bool ShowBuyList { get; set; } = true;

    /// <summary>Let customers browse slabs too, in a list of their own (kiosk and public page). Off until turned on.</summary>
    public bool ShowSlabs { get; set; }

    public const int MinCustomerTimeoutSeconds = 30;
    public const int MaxCustomerTimeoutSeconds = 900;
    public const int MaxBuyListItems = 500;

    /// <summary>Let customers sign in to their account at a kiosk with a PIN: rewards, address and
    /// buy list.</summary>
    public bool CustomerAccounts { get; set; } = true;

    /// <summary>Let new customers make their own account at a kiosk, without staff. Needs <see cref="CustomerAccounts"/>.</summary>
    public bool AllowSignUp { get; set; } = true;

    /// <summary>A signed-in customer who stops using the kiosk for this long is signed out.</summary>
    public int CustomerTimeoutSeconds { get; set; } = 120;

    /// <summary>Let signed-in customers change their own address.</summary>
    public bool AllowAddressEdit { get; set; } = true;

    /// <summary>The most open requests a customer can have before the kiosk takes no more from them.</summary>
    public int MaxActiveBuyListItems { get; set; } = 50;

    /// <summary>Optional text on the kiosk's welcome screen.</summary>
    public string? WelcomeMessage { get; set; }

    public const int MaxPublicTitleLength = 80;
    public const int MaxPublicMessageLength = 300;

    /// <summary>Let anyone, signed out, browse <see cref="LocationIds"/> read-only at <c>/browse</c>. Off until an
    /// administrator turns it on; independent of <see cref="Enabled"/>.</summary>
    public bool PublicBrowsing { get; set; }

    /// <summary>The public page's title, e.g. the store's name (null = a generic one).</summary>
    public string? PublicTitle { get; set; }

    /// <summary>Optional text at the top of the public page.</summary>
    public string? PublicMessage { get; set; }
}
