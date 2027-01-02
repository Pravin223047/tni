using TNI.Blazor.Models.Training;using TNI.Blazor.Services.Authentication;
namespace TNI.Blazor.Services.Training;
public sealed class TrainingApplicationsService(AuthenticatedApiClient api)
{
 public async Task<List<TrainingApplicationModel>> MineAsync()=>await api.GetAsync<List<TrainingApplicationModel>>("api/training-applications/mine")??[];
 public async Task<List<TrainingApplicationModel>> HrAsync(string? search=null,string? status=null)=>(await HrPagedAsync(search,status,1,3)).Items;
 public async Task<TrainingPagedResult> HrPagedAsync(string? search=null,string? status=null,int page=1,int pageSize=10)=>await api.GetAsync<TrainingPagedResult>($"api/training-applications/hr?search={Uri.EscapeDataString(search??"")}&status={Uri.EscapeDataString(status??"")}&page={page}&pageSize={pageSize}")??new();
 public async Task<TrainingApplicationModel> DetailAsync(Guid id)=>await api.GetAsync<TrainingApplicationModel>($"api/training-applications/{id}")??throw new InvalidDataException("Training application not found.");
 public async Task<TrainingApplicationModel> CreateAsync(TrainingSaveRequest r)=>await api.PostAsync<TrainingSaveRequest,TrainingApplicationModel>("api/training-applications",r)??throw new InvalidDataException("Save failed.");
 public async Task<TrainingApplicationModel> UpdateAsync(Guid id,TrainingSaveRequest r)=>await api.PutAsync<TrainingSaveRequest,TrainingApplicationModel>($"api/training-applications/{id}",r)??throw new InvalidDataException("Save failed.");
 public async Task<TrainingApplicationModel> DecisionAsync(Guid id,string decision,string remarks)=>await api.PostAsync<TrainingDecisionRequest,TrainingApplicationModel>($"api/training-applications/{id}/decision",new(decision,remarks))??throw new InvalidDataException("Decision failed.");
 public async Task<TrainingApplicationModel> AcknowledgeManualAsync(Guid id,string remarks)=>await api.PostAsync<TrainingManualAcknowledgementRequest,TrainingApplicationModel>($"api/training-applications/{id}/acknowledge-manual",new(remarks))??throw new InvalidDataException("Acknowledgement failed.");
 public async Task<byte[]?> SponsorshipAsync(Guid id)=>await api.DownloadAsync($"api/training-applications/{id}/sponsorship");
 public async Task LinkClaimAsync(Guid trainingId,Guid claimId)=>await api.PostAsync<object,TrainingApplicationModel>($"api/training-applications/{trainingId}/link-claim",new{ClaimApplicationId=claimId});
}
