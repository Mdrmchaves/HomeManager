using System.Net;
using System.Text.Json;
using HomeManager.Contracts.Pantry;
using ModelContextProtocol;

namespace HomeManager.Mcp.Api;

/// <summary>Turns API failures into tool errors: what happened, then what the agent should do about it.</summary>
internal static class ApiErrors
{
    private const string MayHaveBeenSaved =
        " A alteração pode ou não ter sido gravada: antes de repetir, confira com pantry_get_product, purchases_get_history ou shopping_list_get.";

    public static McpException Unreachable(bool isWrite) => new(
        "Não foi possível falar com a API da despensa, mesmo após novas tentativas. Ela pode estar fora do ar ou ainda iniciando. " +
        "Avise a pessoa e tente de novo em alguns minutos." + (isWrite ? MayHaveBeenSaved : ""));

    public static McpException TimedOut(bool isWrite) => new(
        "A API da despensa não respondeu a tempo. Ela dorme quando fica ociosa e pode levar cerca de um minuto para iniciar. " +
        "Avise a pessoa e tente de novo daqui a pouco." + (isWrite ? MayHaveBeenSaved : ""));

    public static McpException UnexpectedBody(bool isWrite) => new(
        "A API respondeu com sucesso, mas num formato inesperado. Pode haver versões diferentes da API e deste servidor MCP. Avise a pessoa." +
        (isWrite ? MayHaveBeenSaved : ""));

    public static async Task<McpException> FromResponseAsync(HttpResponseMessage response, bool isWrite, CancellationToken ct)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
                return new("A API recusou a chave de acesso: inválida, expirada ou revogada. Não adianta repetir. " +
                    $"Avise a pessoa que é preciso criar outra chave no HomeManager e atualizar {McpSettings.KeyVariable}.");
            case HttpStatusCode.Forbidden:
                return new($"A chave de acesso não tem o escopo {(isWrite ? PantryApi.WriteScope : PantryApi.ReadScope)}, necessário para esta ação. " +
                    "Não adianta repetir. Avise a pessoa que é preciso uma chave com esse escopo.");
            case HttpStatusCode.TooManyRequests:
                var wait = response.Headers.RetryAfter?.Delta is { } delta ? $"{Math.Ceiling(delta.TotalSeconds)} segundos" : "um minuto";
                return new($"Pedidos demais em pouco tempo; este não foi executado. Espere {wait} antes de chamar de novo e junte consultas numa só chamada.");
        }

        if ((int)response.StatusCode >= 500)
            return new($"A API teve um erro interno (HTTP {(int)response.StatusCode}). Avise a pessoa; não repita em sequência." + (isWrite ? MayHaveBeenSaved : ""));

        var (code, message, existingId) = Parse(await response.Content.ReadAsStringAsync(ct));
        if (code is null && message is null)
        {
            return new($"A API recusou o pedido (HTTP {(int)response.StatusCode}) sem explicar. " +
                $"Se acontecer em todas as ferramentas, {McpSettings.UrlVariable} pode estar errada. Avise a pessoa.");
        }

        var text = "A API recusou o pedido" + (isWrite ? " e nada foi gravado." : ".");
        if (message is not null) text += $" Motivo: {PtText.Quote(message)}.";
        if (existingId is not null) text += $" Id existente: {existingId}.";
        if (code is not null) text += $" Código: {code}.";
        return new($"{text}\nO que fazer: {Advice(code)}");
    }

    private static string Advice(string? code) => code switch
    {
        PantryErrorCodes.NotFound =>
            "o id não existe neste household. Busque de novo com a ferramenta de leitura correspondente e use o id que ela devolver.",
        PantryErrorCodes.IncompatibleUnit =>
            "use uma unidade compatível com a do produto (g/kg, ml/l ou un), ou package para contar embalagens. pantry_get_product mostra a unidade.",
        PantryErrorCodes.ProductExists =>
            "não crie outro produto. Se o motivo disser que o produto foi excluído, avise a pessoa que é preciso restaurá-lo no HomeManager. " +
            "Senão, use o id existente como productId.",
        PantryErrorCodes.ProductHasStock =>
            "o produto ainda tem estoque. Confirme com a pessoa se o que resta foi consumido ou descartado.",
        PantryErrorCodes.InsufficientStock =>
            "confira com pantry_get_product e pergunte à pessoa a quantidade certa. Se a contagem do sistema estiver errada, use pantry_correct_lot.",
        PantryErrorCodes.UnknownPackageContent =>
            "não se sabe quanto vem em cada embalagem. Pergunte à pessoa, informe com pantry_correct_lot (packageContent) e repita; ou use a quantidade em embalagens (unit = package).",
        PantryErrorCodes.ExpiredOnEntry =>
            "a validade informada já passou. Confirme a data com a pessoa. Só se ela disser que está certa, chame de novo com force = true.",
        PantryErrorCodes.PossibleDuplicate =>
            "um pedido igual acabou de ser gravado. Pergunte à pessoa se é mesmo para repetir. Só se ela confirmar, chame de novo com force = true.",
        PantryErrorCodes.ReceiptAlreadyImported =>
            "esta nota já foi registrada. Avise a pessoa e não registre de novo; force não contorna. Se a compra anterior estiver errada, desfaça-a antes com pantry_undo.",
        PantryErrorCodes.AlreadyReverted =>
            "essa operação já tinha sido desfeita. Não há mais nada a fazer.",
        PantryErrorCodes.NotRevertible =>
            "em geral o estoque já foi usado depois. Desfaça antes as operações mais recentes, ou ajuste a quantidade com pantry_correct_lot.",
        PantryErrorCodes.AlreadyOnList =>
            "já está na lista de compras. Avise a pessoa; não é preciso adicionar.",
        PantryErrorCodes.Validation or null =>
            "corrija os campos indicados e chame de novo. Se faltar informação, pergunte à pessoa.",
        _ => "explique o motivo à pessoa e pergunte como seguir.",
    };

    /// <summary>Reads either shape of error body: PantryError, or ASP.NET's ValidationProblemDetails.</summary>
    private static (string? Code, string? Message, string? ExistingId) Parse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return default;

            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                var details = errors.EnumerateObject().Select(field =>
                    $"{field.Name}: {(field.Value.ValueKind == JsonValueKind.Array ? string.Join(" ", field.Value.EnumerateArray()) : field.Value)}");
                return (null, string.Join("; ", details), null);
            }
            return (GetString(root, "code"), GetString(root, "message") ?? GetString(root, "title"), GetString(root, "existingId"));
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
