using System.Text.Json.Serialization;

namespace LadirchenApp.Webhost.Models.Commands;

public sealed record SavingsDirectDeductionPayload(
  [property: JsonRequired] string ChildId,
  [property: JsonRequired] decimal Amount,
  [property: JsonRequired] string Reason
);
