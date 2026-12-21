using GameSphere_backend.ServicesResponses;

namespace GameSphere_backend.Features.Shared;

/// <summary>Builds <see cref="ServiceResponse{T}"/> values for the features.</summary>
public static class FeatureResponse
{
    public static ServiceResponse<T> Ok<T>(T data) => new() { Success = true, Type = "Ok", Data = data };

    public static ServiceResponse<T> Fail<T>(string type, string code) => new() { Success = false, Type = type, Message = code };
}
