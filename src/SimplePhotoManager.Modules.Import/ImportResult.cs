namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// The result of running an import.
/// </summary>
/// <param name="Items">One result per planned item, in plan order.</param>
/// <param name="MissingBytes">The space missing at the target, or 0 when there is enough.</param>
public sealed record ImportResult(IReadOnlyList<ImportItemResult> Items, long MissingBytes)
{
    /// <summary>
    /// Gets a value indicating whether the target has too little space, in which case no file is copied.
    /// </summary>
    public bool NotEnoughSpace => MissingBytes > 0;

    /// <summary>
    /// Gets a value indicating whether every photo on the card is safely at the target.
    /// </summary>
    /// <remarks>
    /// True only when every item was imported or found identical at the target; unsupported, unselected,
    /// failed or cancelled items make it false.
    /// </remarks>
    public bool EverythingVerified =>
        Items.All(item => item.Outcome is ImportOutcome.Imported or ImportOutcome.AlreadyThere);
}
