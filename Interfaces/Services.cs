using Netzwerk.DTOs;

namespace Netzwerk.Interfaces;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request);
    Task<AuthResponse> LoginAsync(LoginRequest request);
    Task<AuthResponse> RefreshAsync(string refreshToken);
    Task LogoutAsync(string refreshToken);
    Task LogoutAllAsync(int userId);
    Task<AuthResponse> ChangePasswordAsync(int userId, ChangePasswordRequest request);
    AuthResponse CreateGuest();
}

public interface IUserService
{
    Task<IEnumerable<UserDto>> GetUsersAsync();
    Task<UserDto> GetUserAsync(int userId);
    Task<PublicUserDto> GetPublicUserAsync(int userId);
    Task<UserDto> UpdateUserAsync(int userId, UpdateUserRequest request);
    Task DeleteUserAsync(int userId);
}

public interface IMapService
{
    Task<IEnumerable<MapDto>> GetMapsAsync(bool mine);
    Task<MapDto> GetMapAsync(int mapId);
    Task<MapDto> CreateMapAsync(MapRequest request);
    Task<MapDto> UpdateMapAsync(int mapId, MapRequest request);
    Task DeleteMapAsync(int mapId);
}

public interface IMarkerService
{
    Task<(IReadOnlyList<MarkerDto> Items, int Total)> GetMarkersAsync(MarkerQuery query);
    Task<MarkerDto> GetMarkerAsync(int markerId);
    Task<MarkerDto> CreateMarkerAsync(MarkerRequest request);
    Task<MarkerDto> UpdateMarkerAsync(int markerId, MarkerRequest request);
    Task DeleteMarkerAsync(int markerId);
    Task<MarkerDto> SetStatusAsync(int markerId, string status);
}

public interface ICategoryService
{
    Task<IEnumerable<CategoryDto>> GetCategoriesAsync();
    Task<CategoryDto> GetCategoryAsync(int categoryId);
    Task<CategoryDto> CreateCategoryAsync(CategoryRequest request);
    Task<CategoryDto> UpdateCategoryAsync(int categoryId, CategoryRequest request);
    Task DeleteCategoryAsync(int categoryId);
}

public interface IVoteService
{
    Task<IEnumerable<VoteDto>> GetMyVotesAsync();
    Task<VoteResultDto> VoteAsync(VoteRequest request);
    Task<VoteResultDto> DeleteVoteAsync(int voteId);
}
