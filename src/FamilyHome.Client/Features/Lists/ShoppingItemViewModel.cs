namespace FamilyHome.Client.Features.Lists;

/// <summary>Immutable row of the shopping list, built from a store snapshot (shopping-list-ui, decision 7).</summary>
public sealed record ShoppingItemViewModel(Guid Id, string Title, bool IsDone);
