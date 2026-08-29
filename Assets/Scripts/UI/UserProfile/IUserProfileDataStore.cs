public interface IUserProfileDataStore
{
    UserProfileData Load();
    void Save(UserProfileData data);
}
