using System.Text.Json;
using HomeManager.Contracts.Pantry;

namespace HomeManager.API.Tests.Unit;

public class PantryContractSerializationTests
{
    private static readonly JsonSerializerOptions s_web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Patch_distinguishes_absent_null_and_value()
    {
        var request = JsonSerializer.Deserialize<UpdateLotRequest>("""{"expiresOn":null,"quantity":1.5}""", s_web)!;

        Assert.True(request.ExpiresOn.IsSet);
        Assert.Null(request.ExpiresOn.Value);
        Assert.Equal(1.5m, request.Quantity.Value);
        Assert.False(request.LocationId.IsSet);
    }

    [Fact]
    public void Patch_omits_absent_fields_and_writes_cleared_ones_as_null()
    {
        var json = JsonSerializer.Serialize(
            new UpdateProductRequest { MinQuantity = (decimal?)null, MinUnit = (QuantityUnit?)null, Name = "Farinha" }, s_web);

        Assert.Equal("""{"name":"Farinha","minQuantity":null,"minUnit":null}""", json);
    }

    [Fact]
    public void Patch_rejects_null_for_a_required_field() =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UpdateLotRequest>("""{"quantity":null}""", s_web));

    [Fact]
    public void Enums_are_camel_case_strings()
    {
        Assert.Equal("\"expiringSoon\"", JsonSerializer.Serialize(ExpiryStatus.ExpiringSoon, s_web));
        Assert.Equal(QuantityUnit.Kg, JsonSerializer.Deserialize<QuantityUnit>("\"kg\"", s_web));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<QuantityUnit>("1", s_web));
    }
}
