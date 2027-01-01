using System.IO;
using System.IO.Pipes;
using System.Security.Principal;

namespace Lume.ServiceClient;

internal static class ServicePipe
{
    internal static NamedPipeClientStream Create(string name) => new(".",
        name,
        PipeAccessRights.ReadWrite,
        PipeOptions.Asynchronous,
        TokenImpersonationLevel.Identification,
        HandleInheritability.None);

    internal static async Task Connect(NamedPipeClientStream connection, CancellationToken token)
    {
        await connection.ConnectAsync(1000, token);

        var owner = connection.GetAccessControl().GetOwner(typeof(SecurityIdentifier));

        if (owner is not SecurityIdentifier sid || !sid.IsWellKnown(WellKnownSidType.LocalSystemSid))
        {
            throw new UnauthorizedAccessException();
        }
    }
}
