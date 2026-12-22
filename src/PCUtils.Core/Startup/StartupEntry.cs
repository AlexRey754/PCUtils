using Microsoft.Win32;

namespace PCUtils.Core.Startup;

/// <summary>Место, откуда Windows запускает программы: ключ реестра или папка.</summary>
/// <param name="ApprovalKey">Ключ, где Windows и Диспетчер задач хранят признак «отключено».</param>
public sealed record StartupSource(RegistryHive Hive, string? RunKey, string? Folder, string ApprovalKey)
{
    /// <summary>Общие для всех пользователей записи меняет только администратор.</summary>
    public bool IsForAllUsers => Hive == RegistryHive.LocalMachine;
}

/// <param name="Id">Имя записи в реестре или имя файла в папке автозагрузки.</param>
/// <param name="ProtectionReason">Почему запись нельзя отключить; null, если можно.</param>
public sealed record StartupEntry(
    StartupSource Source,
    string Id,
    string Name,
    string Command,
    string? ExecutablePath,
    bool IsEnabled,
    string? ProtectionReason);
