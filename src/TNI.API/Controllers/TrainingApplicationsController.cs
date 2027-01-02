using System.Security.Claims;using System.Text;using Microsoft.AspNetCore.Authorization;using Microsoft.AspNetCore.Identity;using Microsoft.AspNetCore.Mvc;using Microsoft.EntityFrameworkCore;
using TNI.API.Infrastructure;using TNI.Application.Features.Training;using TNI.Domain.Entities;using TNI.Domain.Enums;using TNI.Domain.Policies;using TNI.Infrastructure.Identity;using TNI.Infrastructure.Persistence.Context;
namespace TNI.API.Controllers;
[ApiController][Authorize][Route("api/training-applications")]
public sealed class TrainingApplicationsController(TNIIntelligenceDbContext db,UserManager<ApplicationUser> users,TrainingEmailDeliveryQueue emailQueue,ISponsorshipLetterPdfGenerator sponsorshipPdf,ITrainingApplicationAnalysisService analysisService,IConfiguration config,ILogger<TrainingApplicationsController> logger):ControllerBase
{
 public sealed record ParticipantInput(string Name,string EmployeeId,string CertificationName,string CurrentSkill,decimal CostPerParticipant,bool IsCostIncluded);
 public sealed record TrainingInput(string Sponsorship,string Mode,int PriorityDays,string CertificationType,string CertificationName,string Subtopic,string Objective,string NeedForTraining,string BusinessJustification,string BusinessPoc,decimal Cost,decimal CostOfCertification,string AreaOfImprovement,string CurrentProficiency,string ExpectedProficiency,List<ParticipantInput> Participants,bool Submit=false);
 public sealed record DecisionInput(string Decision,string Remarks);
 public sealed record LinkClaimInput(Guid ClaimApplicationId);
 private bool TryUser(out Guid id)=>Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out id);
 private async Task<ApplicationUser?> CurrentUser()=>TryUser(out var id)?await users.FindByIdAsync(id.ToString()):null;
 [HttpGet("mine")]public async Task<IActionResult> Mine(CancellationToken ct){if(!TryUser(out var id))return Unauthorized();var rows=await Query().Where(x=>x.EmployeeUserId==id).OrderByDescending(x=>x.UpdatedAt).ToListAsync(ct);return Ok(rows.Select(x=>Map(x,false)));}
 [HttpGet("hr")][Authorize(Policy=TniAdminPolicy.HrAccessPolicy)]public async Task<IActionResult> Hr([FromQuery]string? search,[FromQuery]string? status,CancellationToken ct)
 {
  var q=Query();
  if(Enum.TryParse<TrainingApplicationStatus>(status,true,out var s))q=q.Where(x=>x.Status==s);
  if(!string.IsNullOrWhiteSpace(search))
  {
   // Explicit search must find approved/completed training too:
   // it previously matched only Application ID, certification and
   // Employee ID, so sponsorship reference, employee name/email,
   // status text and the record GUID all returned not found.
   var t=search.Trim();
   var normalized=t.Replace(" ","").Replace("-","");
   var matchedStatuses=Enum.GetValues<TrainingApplicationStatus>()
    .Where(x=>x.ToString().Contains(normalized,StringComparison.OrdinalIgnoreCase)).ToList();
   var ownerIds=await users.Users.AsNoTracking()
    .Where(u=>u.FullName.Contains(t)||(u.Email!=null&&u.Email.Contains(t))||u.EmployeeId.Contains(t))
    .Select(u=>u.Id).ToListAsync(ct);
   var hasGuid=Guid.TryParse(t,out var recordId);
   q=q.Where(x=>x.ApplicationNumber.Contains(t)||x.CertificationName.Contains(t)
    ||x.CertificationType.Contains(t)||x.Subtopic.Contains(t)||x.EmployeeId.Contains(t)
    ||x.Sponsorship.Contains(t)||x.Mode.Contains(t)||x.BusinessPoc.Contains(t)
    ||(x.SponsorshipReference!=null&&x.SponsorshipReference.Contains(t))
    ||matchedStatuses.Contains(x.Status)||ownerIds.Contains(x.EmployeeUserId)
    ||(hasGuid&&x.Id==recordId));
  }
  var rows=await q.OrderByDescending(x=>x.UpdatedAt).Take(200).ToListAsync(ct);
  // List rows previously mapped with no owner, so global-search
  // suggestions showed no employee name/email for training.
  var rowOwnerIds=rows.Select(x=>x.EmployeeUserId).Distinct().ToList();
  var owners=await users.Users.AsNoTracking().Where(u=>rowOwnerIds.Contains(u.Id))
   .ToDictionaryAsync(u=>u.Id,ct);
  return Ok(rows.Select(x=>Map(x,false,owners.GetValueOrDefault(x.EmployeeUserId))));
 }
 [HttpGet("{id:guid}")]public async Task<IActionResult> Detail(Guid id,CancellationToken ct){if(!TryUser(out var uid))return Unauthorized();var a=await Query().SingleOrDefaultAsync(x=>x.Id==id,ct);if(a is null)return NotFound();if(a.EmployeeUserId!=uid&&!TniAdminPolicy.HasHrAccess(User))return Forbid();var owner=await users.FindByIdAsync(a.EmployeeUserId.ToString());return Ok(Map(a,true,owner));}
 [HttpPost]public async Task<IActionResult> Create([FromBody]TrainingInput input,CancellationToken ct){var user=await CurrentUser();if(user is null)return Unauthorized();var error=Validate(input);if(error is not null)return BadRequest(new ProblemDetails{Title=error,Status=400});var a=TrainingApplication.Create(user.Id,user.EmployeeId,$"TNI-TRN-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..37].ToUpperInvariant());db.TrainingApplications.Add(a);Apply(a,input);AddEvent(a,"Created","",a.Status.ToString(),user.Id,"Employee",null);if(input.Submit)await SubmitCoreAsync(a,user.Id,ct);await db.SaveChangesAsync(ct);if(input.Submit)NotifyHr(a,user);return CreatedAtAction(nameof(Detail),new{id=a.Id},Map(a,true,user));}
 [HttpPut("{id:guid}")]public async Task<IActionResult> Update(Guid id,[FromBody]TrainingInput input,CancellationToken ct){var user=await CurrentUser();if(user is null)return Unauthorized();var a=await Query().SingleOrDefaultAsync(x=>x.Id==id,ct);if(a is null)return NotFound();if(a.EmployeeUserId!=user.Id)return Forbid();var error=Validate(input);if(error is not null)return BadRequest(new ProblemDetails{Title=error,Status=400});try{var from=a.Status.ToString();Apply(a,input);AddEvent(a,"Updated",from,a.Status.ToString(),user.Id,"Employee",null);if(input.Submit)await SubmitCoreAsync(a,user.Id,ct);await db.SaveChangesAsync(ct);}catch(InvalidOperationException ex){return Conflict(new ProblemDetails{Title=ex.Message,Status=409});}if(input.Submit)NotifyHr(a,user);return Ok(Map(a,true,user));}
 [HttpPost("{id:guid}/submit")]public async Task<IActionResult> Submit(Guid id,CancellationToken ct){var user=await CurrentUser();if(user is null)return Unauthorized();var a=await Query().SingleOrDefaultAsync(x=>x.Id==id,ct);if(a is null)return NotFound();if(a.EmployeeUserId!=user.Id)return Forbid();try{await SubmitCoreAsync(a,user.Id,ct);await db.SaveChangesAsync(ct);}catch(InvalidOperationException ex){return Conflict(new ProblemDetails{Title=ex.Message,Status=409});}NotifyHr(a,user);return Ok(Map(a,true,user));}
 [HttpPost("{id:guid}/decision")][Authorize(Policy=TniAdminPolicy.HrAccessPolicy)]public async Task<IActionResult> Decision(Guid id,[FromBody]DecisionInput input,CancellationToken ct){var user=await CurrentUser();if(user is null)return Unauthorized();var a=await Query().SingleOrDefaultAsync(x=>x.Id==id,ct);if(a is null)return NotFound();if(a.EmployeeUserId==user.Id)return Conflict(new ProblemDetails{Title="You cannot decide your own training application.",Status=409});var status=input.Decision.Trim().ToLowerInvariant() switch{"approve"=>TrainingApplicationStatus.Approved,"reject"=>TrainingApplicationStatus.Rejected,"request-info"=>TrainingApplicationStatus.RequiresInfo,_=>(TrainingApplicationStatus?)null};if(status is null)return BadRequest(new ProblemDetails{Title="Decision must be approve, reject or request-info.",Status=400});if(status!=TrainingApplicationStatus.Approved&&string.IsNullOrWhiteSpace(input.Remarks))return BadRequest(new ProblemDetails{Title="Remarks are required for rejection or requesting information.",Status=400});try{var from=a.Status.ToString();var reference=status==TrainingApplicationStatus.Approved?$"TNI-SPON-{DateTime.UtcNow:yyyyMMdd}-{a.Id:N}"[..32].ToUpperInvariant():null;a.Decide(status.Value,input.Remarks??"",user.Id,reference);AddEvent(a,"HrDecision",from,a.Status.ToString(),user.Id,TniAdminPolicy.IsExactAdmin(User)?"Administrator":"HRReviewer",input.Remarks);await db.SaveChangesAsync(ct);}catch(InvalidOperationException ex){return Conflict(new ProblemDetails{Title=ex.Message,Status=409});}await NotifyEmployeeAsync(a);var owner=await users.FindByIdAsync(a.EmployeeUserId.ToString());return Ok(Map(a,true,owner));}
 [HttpGet("{id:guid}/sponsorship")]public async Task<IActionResult> Sponsorship(Guid id,CancellationToken ct){if(!TryUser(out var uid))return Unauthorized();var a=await Query().SingleOrDefaultAsync(x=>x.Id==id,ct);if(a is null)return NotFound();if(a.EmployeeUserId!=uid&&!TniAdminPolicy.HasHrAccess(User))return Forbid();if(a.SponsorshipReference is null||a.Status is TrainingApplicationStatus.Draft or TrainingApplicationStatus.InReview or TrainingApplicationStatus.RequiresInfo or TrainingApplicationStatus.Rejected)return Conflict(new ProblemDetails{Title="Sponsorship is generated after HR approval.",Status=409});var pdf=sponsorshipPdf.Generate(await LetterDataAsync(a));return File(pdf,"application/pdf",$"{a.SponsorshipReference}.pdf");}
 private async Task<SponsorshipLetterData> LetterDataAsync(TrainingApplication a){var owner=await users.FindByIdAsync(a.EmployeeUserId.ToString());var reviewer=a.ReviewedBy.HasValue?await users.FindByIdAsync(a.ReviewedBy.Value.ToString()):null;return new(a.SponsorshipReference!,a.ApplicationNumber,owner?.FullName??a.EmployeeId,a.EmployeeId,owner?.Email??"",config["ReportEmail:HrEmail"]??"",a.Sponsorship,a.Mode,a.PriorityDays,a.CertificationType,a.CertificationName,a.Subtopic,a.Objective,a.NeedForTraining,a.BusinessJustification,a.BusinessPoc,a.AreaOfImprovement,a.CurrentProficiency,a.ExpectedProficiency,a.Cost,a.CostOfCertification,a.TotalEstimatedCost,a.HrRemarks,reviewer?.FullName??reviewer?.Email??"HR Reviewer",a.ReviewedAt??a.SponsorshipGeneratedAt??DateTime.UtcNow,a.SponsorshipGeneratedAt??DateTime.UtcNow,a.Participants.Select(p=>new SponsorshipParticipant(p.Name,p.EmployeeId,p.CertificationName,p.CurrentSkill,p.CostPerParticipant,p.IsCostIncluded)).ToList());}
 [HttpPost("{id:guid}/link-claim")]public async Task<IActionResult> LinkClaim(Guid id,[FromBody]LinkClaimInput input,CancellationToken ct){if(!TryUser(out var uid))return Unauthorized();var a=await Query().SingleOrDefaultAsync(x=>x.Id==id,ct);if(a is null)return NotFound();if(a.EmployeeUserId!=uid)return Forbid();var claim=await db.TniApplications.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==input.ClaimApplicationId&&x.EmployeeUserId==uid,ct);if(claim is null)return BadRequest(new ProblemDetails{Title="Claim not found for this employee.",Status=400});try{var from=a.Status.ToString();a.LinkClaim(claim.Id);AddEvent(a,"ClaimLinked",from,a.Status.ToString(),uid,"Employee",claim.ApplicationNumber);await db.SaveChangesAsync(ct);}catch(InvalidOperationException ex){return Conflict(new ProblemDetails{Title=ex.Message,Status=409});}return Ok(Map(a,true));}
 private IQueryable<TrainingApplication> Query()=>db.TrainingApplications.Include(x=>x.Participants).Include(x=>x.Events);
 private void Apply(TrainingApplication a,TrainingInput i)
 {
  var participants=i.Participants.Select(p=>TrainingParticipant.Create(p.Name,p.EmployeeId,p.CertificationName,p.CurrentSkill,p.CostPerParticipant,p.IsCostIncluded)).ToList();
  a.Update(i.Sponsorship,i.Mode,i.PriorityDays,i.CertificationType,i.CertificationName,i.Subtopic,i.Objective,i.NeedForTraining,i.BusinessJustification,i.BusinessPoc,i.Cost,i.CostOfCertification,i.AreaOfImprovement,i.CurrentProficiency,i.ExpectedProficiency,participants);
  // Replacement participants are always new rows. Mark them Added
  // explicitly so EF can never track one as Modified and update a
  // non-existent row when a saved draft is edited/submitted.
  foreach(var participant in participants)db.Entry(participant).State=EntityState.Added;
 }
 private async Task SubmitCoreAsync(TrainingApplication a,Guid uid,CancellationToken ct){var from=a.Status.ToString();var analysis=await analysisService.AnalyzeAsync(a,ct);a.Submit(analysis.Summary,analysis.Recommendation,analysis.Concerns);AddEvent(a,"Submitted",from,a.Status.ToString(),uid,"Employee","AI analysis completed; awaiting HR decision.");}
 private void AddEvent(TrainingApplication a,string type,string from,string to,Guid actor,string role,string? remarks)=>db.TrainingApplicationEvents.Add(TrainingApplicationEvent.Create(a.Id,type,from,to,actor,role,remarks));
 private static string? Validate(TrainingInput i)
 {
  if(new[]{i.Sponsorship,i.Mode,i.CertificationType,i.CertificationName,i.Subtopic,i.Objective,i.NeedForTraining,i.BusinessJustification,i.BusinessPoc,i.AreaOfImprovement,i.CurrentProficiency,i.ExpectedProficiency}.Any(string.IsNullOrWhiteSpace))return "All application details are required.";
  // Lengths mirror the EF column limits: without this check an
  // over-long field reached SaveChanges and failed as a database
  // truncation 500 instead of a clear validation error.
  if(new[]{i.Sponsorship,i.Mode,i.CertificationType,i.CertificationName,i.Subtopic,i.BusinessPoc,i.AreaOfImprovement,i.CurrentProficiency,i.ExpectedProficiency}.Any(x=>x.Length>250))return "Application detail fields must be 250 characters or fewer.";
  if(new[]{i.Objective,i.NeedForTraining,i.BusinessJustification}.Any(x=>x.Length>4000))return "Objective, Need for Training and Business Justification must be 4000 characters or fewer.";
  if(i.PriorityDays is not (30 or 60 or 90))return "Priority must be 30, 60 or 90 days.";
  if(i.Cost<=0||i.CostOfCertification<0)return "Cost must be greater than zero.";
  if(i.Participants.Count==0)return "At least one participant is required.";
  if(i.Participants.Any(p=>new[]{p.Name,p.EmployeeId,p.CertificationName,p.CurrentSkill}.Any(string.IsNullOrWhiteSpace)||p.CostPerParticipant<=0))return "Every participant needs name, Employee ID, certification, current skill and valid cost.";
  if(i.Participants.Any(p=>p.Name.Length>150||p.EmployeeId.Length>50||p.CertificationName.Length>250||p.CurrentSkill.Length>100))return "Participant fields exceed their maximum length.";
  return null;
 }
 // Mail is queued, never awaited in the request (see
 // TrainingEmailDeliveryQueue): submit/decision return as soon as
 // the workflow state is saved, even if SMTP is slow or down.
 private void Enqueue(string recipient,string subject,string heading,string intro,TrainingApplication a,ApplicationUser? owner,string? cc=null,byte[]? attachment=null)
 {
  var message=new TrainingEmailMessage(recipient,subject,heading,intro,Details(a,owner),ActionUrl(a),a.ApplicationNumber,cc,attachment is null?null:$"{a.SponsorshipReference}.pdf",attachment is null?null:"application/pdf",attachment,Guid.NewGuid());
  if(emailQueue.TryEnqueue(message))
   logger.LogInformation("Training email queued. JobId={JobId} ApplicationNumber={ApplicationNumber} To={To} Cc={Cc} AttachmentFileName={AttachmentFileName} AttachmentBytes={AttachmentBytes} Subject={Subject}",message.JobId,a.ApplicationNumber,recipient,cc??"(none)",message.AttachmentFileName??"(none)",attachment?.Length??0,subject);
  else
   logger.LogWarning("Training email queue full; mail dropped. JobId={JobId} ApplicationNumber={ApplicationNumber} To={To} Cc={Cc} AttachmentFileName={AttachmentFileName} AttachmentBytes={AttachmentBytes} Subject={Subject}",message.JobId,a.ApplicationNumber,recipient,cc??"(none)",message.AttachmentFileName??"(none)",attachment?.Length??0,subject);
 }
 private void NotifyHr(TrainingApplication a,ApplicationUser owner)
 {
  var hrEmail=config["ReportEmail:HrEmail"];
  if(string.IsNullOrWhiteSpace(hrEmail))return;
  Enqueue(hrEmail,$"Training application awaiting HR review — {a.CertificationName}","Training Application Awaiting HR Review","A training application has completed AI analysis and is awaiting HR decision.",a,owner);
 }
 private async Task NotifyEmployeeAsync(TrainingApplication a){var employee=await users.FindByIdAsync(a.EmployeeUserId.ToString());if(employee?.Email is null)return;var hrEmail=config["ReportEmail:HrEmail"];byte[]? attachment=null;string? cc=null;if(a.Status==TrainingApplicationStatus.Approved){cc=hrEmail;try{attachment=sponsorshipPdf.Generate(await LetterDataAsync(a));}catch(Exception ex){logger.LogError(ex,"Sponsorship PDF generation failed for {ApplicationNumber}; approval email will be sent without attachment.",a.ApplicationNumber);}}Enqueue(employee.Email,$"Training application {a.Status} — {a.CertificationName}",$"Training Application {a.Status}",a.Status==TrainingApplicationStatus.Approved?(attachment is not null?"Your training application is approved and the sponsorship letter is attached. HR is copied on this email.":"Your training application is approved. HR is copied on this email; download the sponsorship letter from the application page."):"HR has updated your training application.",a,employee,cc,attachment);}
 private List<string> Details(TrainingApplication a,ApplicationUser? owner)=>[$"Application ID: {a.ApplicationNumber}",$"Employee: {owner?.FullName??a.EmployeeId} ({a.EmployeeId})",$"Sponsorship email: {owner?.Email??"Not available"}",$"HR copy email: {config["ReportEmail:HrEmail"]??"Not configured"}",$"Certification: {a.CertificationName}",$"Status: {a.Status}",$"Total estimated cost: ₹{a.TotalEstimatedCost:N2}",$"AI recommendation: {a.AiRecommendation}",$"Sponsorship reference: {a.SponsorshipReference??"Not generated"}",$"HR remarks: {a.HrRemarks??"-"}"];
 private string? ActionUrl(TrainingApplication a){var baseUrl=config["App:PublicBaseUrl"]?.TrimEnd('/');return string.IsNullOrWhiteSpace(baseUrl)?null:$"{baseUrl}/training-applications/{a.Id:D}";}
 private object Map(TrainingApplication a,bool detail,ApplicationUser? owner=null)=>new{a.Id,a.ApplicationNumber,a.EmployeeId,EmployeeName=owner?.FullName,EmployeeEmail=owner?.Email,HrEmail=config["ReportEmail:HrEmail"],Status=a.Status.ToString(),a.Sponsorship,a.Mode,a.PriorityDays,a.CertificationType,a.CertificationName,a.Subtopic,a.Objective,a.NeedForTraining,a.BusinessJustification,a.BusinessPoc,a.Cost,a.CostOfCertification,a.AreaOfImprovement,a.CurrentProficiency,a.ExpectedProficiency,a.TotalEstimatedCost,ParticipantCount=a.Participants.Count,a.AiSummary,a.AiRecommendation,a.AiConcerns,a.AiAnalyzedAt,a.HrRemarks,a.ReviewedAt,a.SponsorshipReference,a.SponsorshipGeneratedAt,a.LinkedClaimApplicationId,a.CreatedAt,a.UpdatedAt,Participants=detail?a.Participants.Select(p=>new{p.Id,p.Name,p.EmployeeId,p.CertificationName,p.CurrentSkill,p.CostPerParticipant,p.IsCostIncluded}):null,Events=detail?a.Events.OrderByDescending(e=>e.OccurredAtUtc).Select(e=>new{e.Id,e.EventType,e.FromStatus,e.ToStatus,e.ActorRole,e.Remarks,e.OccurredAtUtc}):null};
}
