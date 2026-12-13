using System.Text.Json;
using System.Text.Json.Serialization;

namespace HomeManager.Contracts.Pantry;

/// <summary>Enums travel as camelCase strings; numbers are rejected.</summary>
public sealed class CamelCaseEnumConverter<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    where T : struct, Enum;

/// <summary>Base unit a product is measured in.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<ContentUnit>))]
public enum ContentUnit { G, Ml, Un }

/// <summary>Unit accepted in requests. Package counts packages; the others measure content and are converted by the API.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<QuantityUnit>))]
public enum QuantityUnit { Package, G, Kg, Ml, L, Un }

[JsonConverter(typeof(CamelCaseEnumConverter<StockLevel>))]
public enum StockLevel { Ok, Low, Out }

[JsonConverter(typeof(CamelCaseEnumConverter<ExpiryStatus>))]
public enum ExpiryStatus { None, Ok, ExpiringSoon, Expired }

[JsonConverter(typeof(CamelCaseEnumConverter<LotStatus>))]
public enum LotStatus { Active, Depleted }

[JsonConverter(typeof(CamelCaseEnumConverter<MovementType>))]
public enum MovementType { Purchase, Add, Consume, Discard, Adjust, Revert }

/// <summary>Who made the change. Derived from the credential, never sent by the client.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<ChangeSource>))]
public enum ChangeSource { Manual, Agent }

[JsonConverter(typeof(CamelCaseEnumConverter<ShoppingItemStatus>))]
public enum ShoppingItemStatus { Open, Bought, Removed }

[JsonConverter(typeof(CamelCaseEnumConverter<ProductMatch>))]
public enum ProductMatch { Name, ReceiptText }
