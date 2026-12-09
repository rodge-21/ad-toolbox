using ADToolbox.Core.Models;

namespace ADToolbox.Core.Interfaces;

public interface IPasswordResetService
{
    string GeneratePassword(int length = 18);

    string ResetAdAccountPassword(
        ConnectionSession session,
        string username,
        string newPassword,
        bool changePasswordAtLogon = true);
}
