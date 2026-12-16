using global::Dalamud.Bindings.ImGui;
using DeepDungeon.Fsd.Core;

namespace DeepDungeon.Fsd.Dalamud;

internal partial class FsdEngine
{
    private string _targetBlacklistDraft = string.Empty;

    /// <summary>黑名單設定頁：自動選怪要跳過的名稱。</summary>
    private void DrawTargetBlacklistSettings()
    {
        ImGui.Spacing();
        ImGui.Text("怪物黑名單");

        bool enabled = _configuration.CombatTargetBlacklistEnabled;
        if (ImGui.Checkbox("啟用怪物黑名單##fsf_blacklistEnabled", ref enabled))
        {
            _configuration.CombatTargetBlacklistEnabled = enabled;
            _configuration.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("總開關。關閉時清單內容完全不參與選怪，等同沒有黑名單。");

        ImGui.BeginDisabled(!enabled);
        ImGui.TextWrapped("自動選怪會略過下列名稱的怪物；若牠已經對自己或隊友產生仇恨，仍會選中並反擊。");
        ImGui.TextDisabled("比對忽略大小寫、前後空白與全形空白；首領層不受黑名單影響。");
        ImGui.Spacing();

        var entries = _configuration.CombatTargetBlacklist ??= new List<string>();
        ImGui.SetNextItemWidth(240f);
        bool submit = ImGui.InputText("##fsf_blacklistInput", ref _targetBlacklistDraft, 64,
            ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        bool add = ImGui.Button("新增##fsf_blacklistAdd");
        ImGui.SameLine();
        bool canClear = entries.Count > 0;
        ImGui.BeginDisabled(!canClear);
        bool clear = ImGui.Button("全部移除##fsf_blacklistClear");
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered() && canClear)
            ImGui.SetTooltip("清空黑名單，恢復對所有名稱的自動選取。");

        if (add || submit)
            AddTargetBlacklistEntry(_targetBlacklistDraft);

        if (clear)
        {
            entries.Clear();
            _configuration.Save();
        }

        ImGui.Spacing();
        if (entries.Count == 0)
        {
            ImGui.TextDisabled("黑名單為空：目前會自動選取全部符合條件的怪物。");
            ImGui.EndDisabled();
            return;
        }

        ImGui.TextDisabled($"目前 {entries.Count} 個名稱");
        int remove = -1;
        for (int i = 0; i < entries.Count; i++)
        {
            ImGui.PushID(i);
            if (ImGui.Button("移除"))
                remove = i;
            ImGui.SameLine();
            ImGui.TextUnformatted(entries[i]);
            ImGui.PopID();
        }

        if (remove >= 0)
        {
            Service.Log.Info($"[CombatAssist] Target blacklist removed: {entries[remove]}");
            entries.RemoveAt(remove);
            _configuration.Save();
        }

        ImGui.EndDisabled();
    }

    private void AddTargetBlacklistEntry(string entry)
    {
        var entries = _configuration.CombatTargetBlacklist ??= new List<string>();
        var name = TargetBlacklistPolicy.NormalizeEntry(entry);
        if (name.Length == 0)
            return;
        if (TargetBlacklistPolicy.IsDuplicate(name, entries))
        {
            _targetBlacklistDraft = string.Empty;
            return;
        }

        entries.Add(name);
        _targetBlacklistDraft = string.Empty;
        _configuration.Save();
        Service.Log.Info($"[CombatAssist] Target blacklist added: {name}");
    }
}
