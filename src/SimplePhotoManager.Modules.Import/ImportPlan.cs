namespace SimplePhotoManager.Modules.Import;

/// <summary>
/// The result of planning an import.
/// </summary>
/// <param name="Request">The request the plan was made for.</param>
/// <param name="Items">One item per source file, in input order.</param>
/// <param name="Error">The reason the plan is rejected, or <see cref="ImportPlanError.None"/>.</param>
public sealed record ImportPlan(ImportRequest Request, IReadOnlyList<ImportItem> Items, ImportPlanError Error);
