using TNI.Domain.Entities;
namespace TNI.Application.Features.Training;
public sealed record TrainingAnalysis(string Summary,string Recommendation,string Concerns);
/// <summary>Deterministic policy/consistency analysis presented as the AI summary.
/// It never makes the HR decision; HR remains the approver.</summary>
public static class TrainingApplicationAnalyzer
{
 public static TrainingAnalysis Analyze(TrainingApplication a)
 {
  var concerns=new List<string>(); var strengths=new List<string>();
  if(a.Participants.Count==0)concerns.Add("No participants are listed.");
  if(a.Participants.Any(p=>p.CostPerParticipant<=0))concerns.Add("One or more participants have no valid cost.");
  if(a.Participants.GroupBy(p=>p.EmployeeId,StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1))concerns.Add("Duplicate participant Employee IDs were found.");
  if(a.TotalEstimatedCost<=0)concerns.Add("Total estimated cost is zero because no participant cost is included.");
  if(a.Cost>0 && Math.Abs(a.Cost-a.TotalEstimatedCost)>0.01m)concerns.Add($"Application cost ₹{a.Cost:N2} differs from included participant total ₹{a.TotalEstimatedCost:N2}.");
  if(a.BusinessJustification.Length<40)concerns.Add("Business justification is brief; HR may need more business impact detail.");
  else strengths.Add("Business justification is documented.");
  if(string.Equals(a.CurrentProficiency,a.ExpectedProficiency,StringComparison.OrdinalIgnoreCase))concerns.Add("Current and expected proficiency are the same.");
  else strengths.Add($"Proficiency is expected to improve from {a.CurrentProficiency} to {a.ExpectedProficiency}.");
  if(a.PriorityDays is 30 or 60 or 90)strengths.Add($"Priority is set to {a.PriorityDays} days.");
  if(a.Participants.All(p=>string.Equals(p.CertificationName,a.CertificationName,StringComparison.OrdinalIgnoreCase)))strengths.Add("Participant certifications match the application certification.");
  else concerns.Add("One or more participant certifications differ from the application certification.");
  var recommendation=concerns.Count==0?"Approve":concerns.Any(x=>x.Contains("No participants")||x.Contains("zero")||x.Contains("Duplicate"))?"Request Information":"Approve with HR review of concerns";
  var summary=$"{a.CertificationName} ({a.CertificationType}) for {a.Participants.Count} participant(s), {a.Mode} mode, {a.Sponsorship} sponsorship. Total estimated cost ₹{a.TotalEstimatedCost:N2}. Objective: {a.Objective} Need: {a.NeedForTraining} " + (strengths.Count>0?string.Join(" ",strengths):"");
  // AiSummary/AiConcerns columns are 4000 chars and the summary
  // embeds the free-text objective/need: cap both so a long
  // application cannot fail submit on database truncation.
  static string Cap(string value)=>value.Length<=4000?value:value[..3997]+"...";
  return new(Cap(summary.Trim()),recommendation,Cap(concerns.Count==0?"No policy or consistency concerns found.":string.Join("\n",concerns.Select((x,i)=>$"{i+1}. {x}"))));
 }
}
