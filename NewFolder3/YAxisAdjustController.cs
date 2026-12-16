using Dalamud.Bindings.ImGui;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using DeepDungeon.Fsd.Dalamud;
using DeepDungeon.Fsd.Runtime;
using FFXIVClientStructs.FFXIV.Application.Network;
using OmenTools;
using OmenTools.Extensions;
using OmenTools.Info.Game.Packets.Upstream;
using System.Numerics;

namespace NewFolder3;

internal sealed unsafe partial class YAxisAdjustController : IDisposable
{
    private readonly Configuration _configuration;
    private readonly IObjectTable _objects;
    private readonly IPartyList _party;
    private readonly IPluginLog _log;
    private Hook<ZoneClient.Delegates.SendPacket>? _hook;
    private DateTime _nextHookAttemptAtUtc;
    private DateTime _lastHookErrorAtUtc;
    private bool _disposed;
    private DateTime _lastPacketErrorAtUtc;
    private float _overlayOffset = float.NaN;
    private string _overlayLabel = string.Empty;

    // 自動高度會實際寫入偏移設定（和原版一致）：進副本套用非 0 值、Boss 與結果層歸 0、
    // 出本歸 0，滑條、Hook 與頭頂標籤都跟著同一個值。僅供面板顯示是否由自動邏輯決定。
    private bool automaticApplied;

    private float EffectiveOffset => _configuration.MovementYSubtract;

    internal float ActualYOffset
    {
        get
        {
            float offset = EffectiveOffset;
            return _hook is { IsEnabled: true } && float.IsFinite(offset) ? Math.Clamp(offset, -15f, 15f) : 0f;
        }
    }

    public YAxisAdjustController(Configuration configuration, IObjectTable objects, IPartyList party, IPluginLog log)
    {
        _configuration = configuration;
        _objects = objects;
        _party = party;
        _log = log;
    }

    public void Update(in DeepDungeonStateSnapshot state)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        UpdateAutomaticOffset(state);
        UpdateHookState();
    }

    private void UpdateAutomaticOffset(in DeepDungeonStateSnapshot state)
    {
        automaticApplied = false;
        if (!_configuration.AutoYAxisAdjustment)
            return;
        if (ResolveAutomaticOffset(state) is not float offset)
            return;

        automaticApplied = true;
        if (offset != 0f && _configuration.MovementYDisableInParty && _party.Length > 1)
            offset = 0f;
        // 只在真的不同時寫入，避免每幀存檔。
        if (_configuration.MovementYSubtract != offset)
            SetOffset(offset);
    }

    /// <summary>無法判定時回傳 null（過圖、狀態無效、模組尚未就緒），呼叫端保持目前值不動。</summary>
    private float? ResolveAutomaticOffset(in DeepDungeonStateSnapshot state)
    {
#if NEWFOLDER3_U_MODULE
        // U 宮的 +14 / -7 / 0 由模組的樓層階段決定，優先於普通層判定。
        if (state is { DungeonId: 3, IsInDeepDungeonTerritory: true } &&
            ResolveEurekaHeightOffset() is float moduleOffset)
            return moduleOffset;
#endif
        return DeepDungeonFloorClassifier.AutomaticYOffset(state);
    }

    private void UpdateHookState()
    {
        float delta = EffectiveOffset;
        if (!float.IsFinite(delta) || Math.Abs(delta) <= 0.0001f)
        {
            _hook?.Dispose();
            _hook = null;
            _nextHookAttemptAtUtc = default;
            return;
        }
        if (_hook != null) return;
        // 建立 Hook 失敗時不再永久放棄，5 秒後重試；opcode 在登入後才就緒。
        if (DateTime.UtcNow < _nextHookAttemptAtUtc) return;

        try
        {
            if (UpstreamOpcode.PositionUpdateOpcode <= 0 || UpstreamOpcode.PositionUpdateInstanceOpcode <= 0 ||
                UpstreamOpcode.PositionUpdateOpcode == UpstreamOpcode.PositionUpdateInstanceOpcode)
                throw new InvalidOperationException("Movement packet opcodes are unavailable.");
            _hook = DService.Instance().Hook.HookFromMemberFunction(
                typeof(ZoneClient.MemberFunctionPointers), "SendPacket",
                (ZoneClient.Delegates.SendPacket)OnSendPacket);
            _hook.Enable();
            if (!_hook.IsEnabled)
                throw new InvalidOperationException("Y-axis packet hook did not enable.");
        }
        catch (Exception error)
        {
            _hook?.Dispose();
            _hook = null;
            _nextHookAttemptAtUtc = DateTime.UtcNow.AddSeconds(5);
            if (DateTime.UtcNow - _lastHookErrorAtUtc >= TimeSpan.FromSeconds(30))
            {
                _lastHookErrorAtUtc = DateTime.UtcNow;
                _log.Warning($"[YAxis] Could not enable movement packet adjustment: {error.Message}");
            }
        }
    }

    private bool OnSendPacket(ZoneClient* client, nint packet, uint a3, uint a4, bool prioritize)
    {
        try
        {
            if (packet != 0)
            {
                int opcode = *(ushort*)packet;
                if ((opcode == UpstreamOpcode.PositionUpdateOpcode || opcode == UpstreamOpcode.PositionUpdateInstanceOpcode) &&
                    _objects.LocalPlayer is { } player)
                    YAxisPacketAdjustment.TryAdjust(packet, opcode == UpstreamOpcode.PositionUpdateInstanceOpcode,
                        EffectiveOffset, player.Position);
            }
        }
        catch (Exception error)
        {
            DateTime now = DateTime.UtcNow;
            if (now - _lastPacketErrorAtUtc >= TimeSpan.FromSeconds(2))
            {
                _lastPacketErrorAtUtc = now;
                _log.Warning($"[YAxis] Movement packet adjustment failed: {error.Message}");
            }
        }
        return _hook!.Original(client, packet, a3, a4, prioritize);
    }

    private void SetOffset(float offset)
    {
        _configuration.MovementYSubtract = Math.Clamp(offset, -15f, 15f);
        _configuration.Save(_configuration.Fsd);
    }

    public void DrawOverlay()
    {
        float offset = EffectiveOffset;
        if (_disposed || !float.IsFinite(offset) || Math.Abs(offset) <= 0.0001f ||
            _objects.LocalPlayer is not { } player)
            return;

        offset = Math.Clamp(offset, -15f, 15f);
        if (_overlayOffset != offset)
        {
            _overlayOffset = offset;
            _overlayLabel = $"Y offset\n{offset:+0.0;-0.0}m";
        }

        WorldDrawHelper.DrawWorldLabel(
            ImGui.GetBackgroundDrawList(),
            player.Position + new Vector3(0f, 2.2f, 0f),
            _overlayLabel,
            ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 0.95f, 0.5f, 1f)),
            ImGui.ColorConvertFloat4ToU32(new Vector4(0f, 0f, 0f, 0.72f)),
            borderColor: ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 0.75f, 0.25f, 0.95f)),
            anchorY: 1.0f,
            rounding: 2f);
    }

    public void DrawSettings()
    {
        ImGui.Text("座標Y軸偏移");
        float offset = _configuration.MovementYSubtract;
        if (ImGui.SliderFloat("米##YAxis", ref offset, -15f, 15f, "%.1f"))
            SetOffset(offset);
        if (ImGui.Button("設定為0")) SetOffset(0f);
        ImGui.SameLine();
        if (ImGui.Button("設定為-7")) SetOffset(-7f);
        ImGui.SameLine();
        if (ImGui.Button("設定為+11")) SetOffset(11f);
        ImGui.Spacing();

        if (_configuration.AutoYAxisAdjustment)
            ImGui.TextDisabled(automaticApplied
                ? $"目前生效：{_configuration.MovementYSubtract:+0.0;-0.0}m（自動）"
                : $"目前生效：{_configuration.MovementYSubtract:+0.0;-0.0}m（手動，等進入地宮）");

        bool automatic = _configuration.AutoYAxisAdjustment;
        if (ImGui.Checkbox("於深宮自動設定偏移", ref automatic))
        {
            _configuration.AutoYAxisAdjustment = automatic;
            _configuration.Save(_configuration.Fsd);
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("開啟後偏移由樓層自動切換並寫回這個滑條：\n" +
                             "普通層 -7m、Boss 與結果層 0m、離開地宮 0m；\n" +
                             "U 宮（天宮）交給模組決定：開箱 -7m、開門／戰鬥 +14m、Boss 與結果 0m。\n" +
                             "過圖與狀態未就緒時保持原值不動。");
        ImGui.BeginDisabled(!automatic);
        bool disableInParty = _configuration.MovementYDisableInParty;
        if (ImGui.Checkbox("在隊伍內不自動偏移", ref disableInParty))
        {
            _configuration.MovementYDisableInParty = disableInParty;
            _configuration.Save(_configuration.Fsd);
        }
        ImGui.EndDisabled();
        ImGui.Spacing();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _hook?.Dispose();
        _hook = null;
        _disposed = true;
    }
}
