using System.Security.AccessControl;
using System.Security.Principal;

namespace AdBlocker.Core;

/// <summary>
/// The folder of the service. What lies in it decides about the DNS of this PC, so only Windows and administrators may write there.
/// Everybody may create folders beside it, so one that was put there by somebody else is not used but replaced.
/// </summary>
public static class OwnFolder
{
    private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    /// <summary>For the service, which has the rights for it.</summary>
    public static void Make(string folder)
    {
        if (Path.Exists(folder) && !IsOurs(folder)) Remove(folder);
        var rights = new DirectorySecurity();
        rights.SetAccessRuleProtection(true, false);
        foreach (var (who, what) in new[] { (System, FileSystemRights.FullControl), (Administrators, FileSystemRights.FullControl), (new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute) })
            rights.AddAccessRule(new FileSystemAccessRule(who, what, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var it = new DirectoryInfo(folder);
        if (it.Exists) it.SetAccessControl(rights); else it.Create(rights);
        // Somebody may have been quicker between the two steps, or have left a file there while everybody could.
        if (!IsOurs(folder)) throw new UnauthorizedAccessException("The folder of the service belongs to somebody else.");
        foreach (var inside in it.EnumerateFileSystemInfos())
            if (!IsOurs(inside.FullName)) Remove(inside.FullName);
    }

    /// <summary>True if it was made by Windows or an administrator and is no link to another place.</summary>
    public static bool IsOurs(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0) return false;
            FileSystemSecurity rights = (attributes & FileAttributes.Directory) != 0
                ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Owner) : new FileInfo(path).GetAccessControl(AccessControlSections.Owner);
            return rights.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner && (owner == System || owner == Administrators);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void Remove(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.Directory) == 0) File.Delete(path);
        else Directory.Delete(path, true); // of a link only the link goes
    }
}
