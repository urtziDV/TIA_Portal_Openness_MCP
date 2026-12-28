using Microsoft.Extensions.Logging;
using Siemens.Engineering;
using Siemens.Engineering.Cax;
using Siemens.Engineering.Compiler;
using Siemens.Engineering.Connection;
using Siemens.Engineering.Download;
using Siemens.Engineering.Download.Configurations;
using Siemens.Engineering.Hmi;
using Siemens.Engineering.Online;
using Siemens.Engineering.Online.Configurations;
using Siemens.Engineering.SW.Alarm;
using Siemens.Engineering.SW.OpcUa;
using Siemens.Engineering.HmiUnified;
using Siemens.Engineering.HW;
using Siemens.Engineering.HW.Features;
using Siemens.Engineering.Multiuser;
using Siemens.Engineering.Safety;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Types;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Security;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using TiaMcpServer.ModelContextProtocol;

namespace TiaMcpServer.Siemens
{
    // Partial: private helper. Extracted from Portal.cs (god-file split); behavior unchanged.
    public partial class Portal
    {
        #region private helper

        private bool IsPortalNull()
        {
            if (_portal == null)
            {
                _logger?.LogWarning("No TIA portal available.");

                return true;
            }

            return false;
        }

        private bool IsProjectNull()
        {
            if (_project == null)
            {
                // Self-heal for less-capable AI drivers that call a tool before Connect/Open.
                // Deliberately conservative (this is a 99-call-site predicate):
                //   - connected but unbound  -> rebind a project already open in the TIA UI;
                //   - not connected, but a TIA process is already running -> attach & bind it;
                //   - not connected and no TIA running -> do NOT launch (would be a slow failure);
                //     fall through to the actionable "no project" message so the AI calls Connect.
                try
                {
                    if (_portal != null)
                    {
                        GetState();
                    }
                    else
                    {
                        bool tiaRunning = false;
                        try { tiaRunning = TiaPortal.GetProcesses().Any(); } catch { }
                        if (tiaRunning) ConnectPortal();
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "IsProjectNull self-heal (auto connect/bind) failed");
                }
            }

            if (_project == null)
            {
                _logger?.LogWarning("No TIA project available.");

                return true;
            }

            return false;
        }

        private bool IsSessionNull()
        {
            if (_session == null)
            {
                _logger?.LogWarning("No TIA session available.");

                return true;
            }

            return false;
        }

        #region  GetTree ...

        private string GetTreePrefix(List<bool> ancestorStates, bool isLast)
        {
            var prefix = new StringBuilder();
            
            // Build prefix based on ancestor states
            for (int i = 0; i < ancestorStates.Count; i++)
            {
                prefix.Append(ancestorStates[i] ? "    " : "│   ");
            }
            
            // Add current level connector
            prefix.Append(isLast ? "└── " : "├── ");
            return prefix.ToString();
        }

        private void GetProjectTreeDevices(StringBuilder sb, DeviceComposition devices, List<bool> ancestorStates)
        {
            if (devices.Count == 0) return;
            
            // Check if this is the last main section
            var hasOtherSections = (_project?.DeviceGroups != null && _project.DeviceGroups.Count > 0) ||
                                  (_project?.UngroupedDevicesGroup != null);
            var isLastMainSection = !hasOtherSections;
            
            sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastMainSection)}Devices [Collection]");

            var deviceList = devices.ToList();
            var newAncestorStates = new List<bool>(ancestorStates) { isLastMainSection };
            
            for (int i = 0; i < deviceList.Count; i++)
            {
                var device = deviceList[i];
                var isLastDevice = i == deviceList.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastDevice)}{device.Name} [Device: {device.TypeIdentifier}]");

                if (device.DeviceItems != null && device.DeviceItems.Count > 0)
                {
                    GetProjectTreeDeviceItemsRecursive(sb, device.DeviceItems, new List<bool>(newAncestorStates) { isLastDevice });
                }
            }
        }

        private void GetProjectTreeGroups(StringBuilder sb, DeviceUserGroupComposition groups, List<bool> ancestorStates)
        {
            if (groups.Count == 0) return;
            
            var isLastMainSection = _project?.UngroupedDevicesGroup == null;
            
            sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastMainSection)}Groups [Collection]");

            var groupList = groups.ToList();
            var newAncestorStates = new List<bool>(ancestorStates) { isLastMainSection };
            
            for (int i = 0; i < groupList.Count; i++)
            {
                var group = groupList[i];
                var isLastGroup = i == groupList.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastGroup)}{group.Name} [Group]");

                var groupAncestorStates = new List<bool>(newAncestorStates) { isLastGroup };
                
                if (group.Devices != null && group.Devices.Count > 0)
                {
                    GetProjectTreeGroupDevices(sb, group.Devices, groupAncestorStates, group.Groups != null && group.Groups.Count > 0);
                }
                
                if (group.Groups != null && group.Groups.Count > 0)
                {
                    GetProjectTreeSubGroups(sb, group.Groups, groupAncestorStates);
                }
            }
        }
        
        private void GetProjectTreeGroupDevices(StringBuilder sb, DeviceComposition devices, List<bool> ancestorStates, bool hasSubGroups)
        {
            var deviceList = devices.ToList();
            
            for (int i = 0; i < deviceList.Count; i++)
            {
                var device = deviceList[i];
                var isLastDevice = i == deviceList.Count - 1 && !hasSubGroups;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastDevice)}{device.Name} [Device]");
                
                if (device.DeviceItems != null && device.DeviceItems.Count > 0)
                {
                    GetProjectTreeDeviceItemsRecursive(sb, device.DeviceItems, new List<bool>(ancestorStates) { isLastDevice });
                }
            }
        }
        
        private void GetProjectTreeSubGroups(StringBuilder sb, DeviceUserGroupComposition groups, List<bool> ancestorStates)
        {
            var groupList = groups.ToList();
            
            for (int i = 0; i < groupList.Count; i++)
            {
                var group = groupList[i];
                var isLastGroup = i == groupList.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastGroup)}{group.Name} [Subgroup]");
                
                var groupAncestorStates = new List<bool>(ancestorStates) { isLastGroup };
                
                if (group.Devices != null && group.Devices.Count > 0)
                {
                    GetProjectTreeGroupDevices(sb, group.Devices, groupAncestorStates, group.Groups != null && group.Groups.Count > 0);
                }
                
                if (group.Groups != null && group.Groups.Count > 0)
                {
                    GetProjectTreeSubGroups(sb, group.Groups, groupAncestorStates);
                }
            }
        }

        private void GetProjectTreeDeviceItemsRecursive(StringBuilder sb, DeviceItemComposition deviceItems, List<bool> ancestorStates)
        {
            var deviceItemsList = deviceItems.ToList();
            
            for (int i = 0; i < deviceItemsList.Count; i++)
            {
                var deviceItem = deviceItemsList[i];
                var isLastDeviceItem = i == deviceItemsList.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastDeviceItem)}{deviceItem.Name} [DeviceItem]");
                
                var itemAncestorStates = new List<bool>(ancestorStates) { isLastDeviceItem };
                
                // Get software first
                GetProjectTreeDeviceItemSoftware(sb, deviceItem, itemAncestorStates);
                
                // Then get items
                if (deviceItem.Items != null && deviceItem.Items.Count > 0)
                {
                    GetProjectTreeItems(sb, deviceItem.Items, itemAncestorStates, deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0);
                }
                
                // Finally get sub-device items
                if (deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0)
                {
                    GetProjectTreeDeviceItemsRecursive(sb, deviceItem.DeviceItems, itemAncestorStates);
                }
            }
        }
        
        private void GetProjectTreeItems(StringBuilder sb, DeviceItemAssociation items, List<bool> ancestorStates, bool hasSubDeviceItems)
        {
            var itemsList = items.ToList();
            
            for (int i = 0; i < itemsList.Count; i++)
            {
                var subItem = itemsList[i];
                var isLastItem = i == itemsList.Count - 1 && !hasSubDeviceItems;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastItem)}{subItem.Name} [Hardware Component]");
            }
        }


        private void GetProjectTreeDeviceItemSoftware(StringBuilder sb, DeviceItem deviceItem, List<bool> ancestorStates)
        {
            var softwareContainer = deviceItem.GetService<SoftwareContainer>();
            var hasSoftware = false;
            
            //PLC software
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                var hasOtherItems = (deviceItem.Items != null && deviceItem.Items.Count > 0) ||
                                   (deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0);
                sb.AppendLine($"{GetTreePrefix(ancestorStates, !hasOtherItems)}PlcSoftware: {plcSoftware.Name} [PLC Program]");
                hasSoftware = true;
            }

            //WinCC HMI software
            if (softwareContainer?.Software is HmiTarget hmiTarget)
            {
                var hasOtherItems = (deviceItem.Items != null && deviceItem.Items.Count > 0) ||
                                   (deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0);
                sb.AppendLine($"{GetTreePrefix(ancestorStates, !hasOtherItems && !hasSoftware)}HmiTarget: {hmiTarget.Name} [HMI Program]");
            }

            //Unified HMI software: dlls will only exist on TIA Portal V19 and newer.
            if (Engineering.TiaMajorVersion >= 19)
                TryGetUnifiedSoftware(sb, deviceItem, ancestorStates, softwareContainer, hasSoftware);
        }

        private bool TryGetUnifiedSoftware(StringBuilder sb, DeviceItem deviceItem, List<bool> ancestorStates, SoftwareContainer? softwareContainer, bool hasSoftware)
        {
            if (softwareContainer?.Software is HmiSoftware hmiSoftware)
            {
                var hasOtherItems = (deviceItem.Items != null && deviceItem.Items.Count > 0) ||
                                    (deviceItem.DeviceItems != null && deviceItem.DeviceItems.Count > 0);
                sb.AppendLine($"{GetTreePrefix(ancestorStates, !hasOtherItems && !hasSoftware)}HmiSoftware: {hmiSoftware.Name} [HMI Program]");
                hasSoftware = true;
            }

            return hasSoftware;
        }

        private void GetProjectTreeUngroupedDeviceGroup(StringBuilder sb, DeviceSystemGroup ungroupedDevicesGroup, List<bool> ancestorStates)
        {
            sb.AppendLine($"{GetTreePrefix(ancestorStates, true)}UngroupedDevicesGroup: {ungroupedDevicesGroup.Name} [System Group]");

            if (ungroupedDevicesGroup.Devices != null && ungroupedDevicesGroup.Devices.Count > 0)
            {
                var deviceList = ungroupedDevicesGroup.Devices.ToList();
                var newAncestorStates = new List<bool>(ancestorStates) { true };
                
                for (int i = 0; i < deviceList.Count; i++)
                {
                    var device = deviceList[i];
                    var isLastDevice = i == deviceList.Count - 1;
                    
                    sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastDevice)}{device.Name} [{device.TypeIdentifier}]");
                }
            }
        }

        #endregion

        #region GetSoftwareTree ...

        public string GetSoftwareTree(string softwarePath)
        {
            _logger?.LogInformation("Getting software tree for path: {SoftwarePath}", softwarePath);

            if (IsProjectNull())
            {
                // Previously returned empty string, making callers report "Failed retrieving software tree"
                // + InternalError instead of telling the user to call Connect first.
                throw new PortalException(PortalErrorCode.InvalidState,
                    "GetSoftwareTree: no project is open. Call Connect + OpenProject "
                    + "(or AttachToOpenProject) first.");
            }

            try
            {
                var softwareContainer = GetSoftwareContainer(softwarePath);
                if (softwareContainer?.Software is PlcSoftware plcSoftware)
                {
                    StringBuilder sb = new();
                    sb.AppendLine($"{plcSoftware.Name} [PLC Software]");
                    
                    var ancestorStates = new List<bool>();
                    var sections = new List<Action>();
                    
                    var hasBlocks = plcSoftware.BlockGroup != null;
                    var hasTypes = plcSoftware.TypeGroup != null;
                    // Software units are only reachable through PlcUnitProvider; list each unit's blocks under
                    // "Software units/<unit>", the same prefix the block tools accept (#55).
                    var units = GetPlcUnits(plcSoftware, out _).Where(u => u.BlockGroup != null).ToList();

                    // Add blocks section
                    if (hasBlocks)
                    {
                        var blockGroup = plcSoftware.BlockGroup;
                        if (blockGroup != null)
                        {
                            sections.Add(() => GetSoftwareTreeBlockGroup(sb, blockGroup, ancestorStates, "Program blocks", !hasTypes && units.Count == 0));
                        }
                    }
                    
                    // Add types section
                    if (hasTypes)
                    {
                        var typeGroup = plcSoftware.TypeGroup;
                        if (typeGroup != null)
                        {
                            sections.Add(() => GetSoftwareTreeTypeGroup(sb, typeGroup, ancestorStates, "PLC data types", units.Count == 0));
                        }
                    }

                    for (int u = 0; u < units.Count; u++)
                    {
                        var unit = units[u];
                        var isLast = u == units.Count - 1;
                        sections.Add(() => GetSoftwareTreeBlockGroup(sb, unit.BlockGroup, ancestorStates, $"{SoftwareUnitsRoot}/{unit.Name}", isLast));
                    }

                    
                    // Execute sections
                    for (int i = 0; i < sections.Count; i++)
                    {
                        sections[i]();
                    }

                    return sb.ToString();
                }
                else
                {
                    // Previously returned a "not found" sentence as the tree body, causing non-empty checks
                    // to report outcome=Success with a contradictory body.
                    throw new PortalException(PortalErrorCode.NotFound,
                        $"GetSoftwareTree: PLC software not found at '{softwarePath}'." + AvailablePlcPathsSuffix());
                }
            }
            catch (PortalException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error getting software tree for {SoftwarePath}", softwarePath);
                // Similarly, previously returned exception text as a tree body (making mid-walk failure look like success).
                throw new PortalException(PortalErrorCode.OpennessError,
                    $"GetSoftwareTree failed halfway through '{softwarePath}': {ex.Message}. "
                    + "The tree would have been INCOMPLETE, so it is not returned.", null, ex);
            }
        }
        
        private void GetSoftwareTreeBlockGroup(StringBuilder sb, PlcBlockGroup blockGroup, List<bool> ancestorStates, string groupLabel, bool isLastSection)
        {
            sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastSection)}{groupLabel}"); // [Collection]
            var newAncestorStates = new List<bool>(ancestorStates) { isLastSection };
            
            // Get blocks in this group
            var blocks = blockGroup.Blocks.ToList();
            var subGroups = blockGroup.Groups.ToList();
            
            // First, add all blocks
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                // Block is last only if it's the last block AND there are no subgroups following
                var isLastBlock = (i == blocks.Count - 1) && (subGroups.Count == 0);

                var blockTypeName = new[] { "ArrayDB", "GlobalDB", "InstanceDB" }.Contains(block.GetType().Name)
                    ? "DB"
                    : block.GetType().Name;

                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastBlock)}{block.Name} [{blockTypeName}{block.Number}, {block.ProgrammingLanguage}]");
            }
            
            // Then, add all subgroups recursively
            for (int i = 0; i < subGroups.Count; i++)
            {
                var subGroup = subGroups[i];
                var isLastGroup = i == subGroups.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastGroup)}{subGroup.Name}"); // [Block Group]

                var groupAncestorStates = new List<bool>(newAncestorStates) { isLastGroup };
                GetSoftwareTreeBlockGroupRecursive(sb, subGroup, groupAncestorStates);
            }
        }
        
        private void GetSoftwareTreeBlockGroupRecursive(StringBuilder sb, PlcBlockGroup blockGroup, List<bool> ancestorStates)
        {
            // Get blocks in this group
            var blocks = blockGroup.Blocks.ToList();
            var subGroups = blockGroup.Groups.ToList();
            
            // First, add all blocks
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                // Block is last only if it's the last block AND there are no subgroups following
                var isLastBlock = (i == blocks.Count - 1) && (subGroups.Count == 0);

                var blockTypeName = new[] { "ArrayDB", "GlobalDB", "InstanceDB" }.Contains(block.GetType().Name)
                    ? "DB"
                    : block.GetType().Name;

                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastBlock)}{block.Name} [{blockTypeName}{block.Number}, {block.ProgrammingLanguage}]");
            }
            
            // Then, add all subgroups recursively
            for (int i = 0; i < subGroups.Count; i++)
            {
                var subGroup = subGroups[i];
                var isLastGroup = i == subGroups.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastGroup)}{subGroup.Name}"); // [Block Group]

                var groupAncestorStates = new List<bool>(ancestorStates) { isLastGroup };
                GetSoftwareTreeBlockGroupRecursive(sb, subGroup, groupAncestorStates);
            }
        }
        
        private void GetSoftwareTreeTypeGroup(StringBuilder sb, PlcTypeGroup typeGroup, List<bool> ancestorStates, string groupLabel, bool isLastSection)
        {
            
            sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastSection)}{groupLabel}"); // [Collection]
            var newAncestorStates = new List<bool>(ancestorStates) { isLastSection };
            
            // Get types in this group
            var types = typeGroup.Types.ToList();
            var subGroups = typeGroup.Groups.ToList();
            
            // First, add all types
            for (int i = 0; i < types.Count; i++)
            {
                var type = types[i];
                // Type is last only if it's the last type AND there are no subgroups following
                var isLastType = (i == types.Count - 1) && (subGroups.Count == 0);

                var typeTypeName = type.GetType().Name;
                typeTypeName = typeTypeName=="PlcStruct" ? "UDT": typeTypeName;

                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastType)}{type.Name} [{typeTypeName}]");
            }
            
            // Then, add all subgroups recursively
            for (int i = 0; i < subGroups.Count; i++)
            {
                var subGroup = subGroups[i];
                var isLastGroup = i == subGroups.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(newAncestorStates, isLastGroup)}{subGroup.Name}"); // [Type Group]

                var groupAncestorStates = new List<bool>(newAncestorStates) { isLastGroup };
                GetSoftwareTreeTypeGroupRecursive(sb, subGroup, groupAncestorStates);
            }
        }
        
        private void GetSoftwareTreeTypeGroupRecursive(StringBuilder sb, PlcTypeGroup typeGroup, List<bool> ancestorStates)
        {
            // Get types in this group
            var types = typeGroup.Types.ToList();
            var subGroups = typeGroup.Groups.ToList();
            
            // First, add all types
            for (int i = 0; i < types.Count; i++)
            {
                var type = types[i];
                // Type is last only if it's the last type AND there are no subgroups following
                var isLastType = (i == types.Count - 1) && (subGroups.Count == 0);

                var typeTypeName = type.GetType().Name;
                typeTypeName = typeTypeName == "PlcStruct" ? "UDT" : typeTypeName;

                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastType)}{type.Name} [{typeTypeName}]");
            }
            
            // Then, add all subgroups recursively
            for (int i = 0; i < subGroups.Count; i++)
            {
                var subGroup = subGroups[i];
                var isLastGroup = i == subGroups.Count - 1;
                
                sb.AppendLine($"{GetTreePrefix(ancestorStates, isLastGroup)}{subGroup.Name}"); // [Type Group]

                var groupAncestorStates = new List<bool>(ancestorStates) { isLastGroup };
                GetSoftwareTreeTypeGroupRecursive(sb, subGroup, groupAncestorStates);
            }
        }

        #endregion

        #region GetSoftwareContainer ...

        /// <summary>
        /// Resolve a TIA Openness service (e.g. OnlineProvider, DownloadProvider) for a given
        /// PLC software path. Tries the PlcSoftware first, then walks up the SoftwareContainer's
        /// DeviceItem chain. Required because some hardware variants (notably 1200-series CPUs in
        /// nested device groups) only expose Online/Download providers on the CPU DeviceItem,
        /// not on the PlcSoftware itself.
        /// </summary>
        private T? ResolvePlcService<T>(string softwarePath, PlcSoftware plcSoftware)
            where T : class, IEngineeringService
        {
            var direct = plcSoftware.GetService<T>();
            if (direct != null) return direct;

            var sc = GetSoftwareContainer(softwarePath);
            var di = sc?.Parent as DeviceItem;
            while (di != null)
            {
                var s = di.GetService<T>();
                if (s != null) return s;
                di = di.Parent as DeviceItem;
            }
            return null;
        }

        /// <summary>
        /// Subscribes a password handler to the OnlineLegitimation event so a protected CPU
        /// can be authenticated during GoOnline / Download. Returns an IDisposable that
        /// unsubscribes when disposed; callers MUST dispose to avoid handler leaks.
        /// Returns null when no password is provided or the configuration object is not a
        /// ConnectionConfiguration (no event to hook).
        /// </summary>
        private static IDisposable? AttachPasswordHandler(object? configuration, string? password)
        {
            if (string.IsNullOrEmpty(password) || configuration is not ConnectionConfiguration conn)
                return null;

            // Build the SecureString once. The same instance can be reused across multiple
            // legitimation prompts within the same call (e.g., read-then-write access).
            var secure = new SecureString();
            foreach (var c in password!) secure.AppendChar(c);
            secure.MakeReadOnly();

            OnlineConfigurationDelegate handler = (cfg) =>
            {
                if (cfg is OnlinePasswordConfiguration pwdCfg)
                {
                    pwdCfg.SetPassword(secure);
                }
            };
            conn.OnlineLegitimation += handler;
            return new HandlerScope(() => conn.OnlineLegitimation -= handler);
        }

        private sealed class HandlerScope : IDisposable
        {
            private Action? _detach;
            public HandlerScope(Action detach) { _detach = detach; }
            public void Dispose() { _detach?.Invoke(); _detach = null; }
        }

        private SoftwareContainer? GetSoftwareContainer(string softwarePath)
        {
            // Clear here rather than inside ResolveSoftwareContainerUncached so cached hits start from a clean state.
            _deviceScanFirstError = null;

            if (_project == null)
            {
                if (_softwareCacheProject != null) { _softwareContainerCache.Clear(); _softwareCacheProject = null; }
                return null;
            }

            // Invalidate cached resolutions whenever the open project instance changes
            // (open/close/create/attach all reassign _project). Free check, no COM call.
            if (!ReferenceEquals(_project, _softwareCacheProject))
            {
                _softwareContainerCache.Clear();
                _softwareCacheProject = _project;
            }

            if (_softwareContainerCache.TryGetValue(softwarePath, out var cached))
            {
                return cached;
            }

            var resolved = ResolveSoftwareContainerUncached(softwarePath);
            if (resolved != null)
            {
                _softwareContainerCache[softwarePath] = resolved;
            }
            return resolved;
        }

        private SoftwareContainer? ResolveSoftwareContainerUncached(string softwarePath)
        {
            if (_project == null)
            {
                return null;
            }

            string[] pathSegments = softwarePath.Split('/');
            int index = 0;

            if (index >= pathSegments.Length)
                return null;

            string segment = pathSegments[index];
            SoftwareContainer? softwareContainer = null;

            // in Devices
            if (_project.Devices != null)
            {
                softwareContainer = GetSoftwareContainerInDevices(_project.Devices, pathSegments, index);
                if (softwareContainer != null)
                {
                    return softwareContainer;
                }
            }

            // in Groups
            if (_project.DeviceGroups != null)
            {
                softwareContainer = GetSoftwareContainerInGroups(_project.DeviceGroups, pathSegments, index);
                if (softwareContainer != null)
                {
                    return softwareContainer;
                }
            }

            return null;
        }

        private SoftwareContainer? GetSoftwareContainerInDevices(DeviceComposition devices, string[] pathSegments, int index)
        {

            if (index >= pathSegments.Length)
                return null;

            string segment = pathSegments[index];
            string nextSegment = index + 1 < pathSegments.Length ? pathSegments[index + 1] : string.Empty;

            if (devices != null)
            {
                SoftwareContainer? softwareContainer = null;
                Device? device = null;
                DeviceItem? deviceItem = null;

                // a pc based plc has a Device.Name = 'PC-System_1' or something like that, which is visible in the TIA-Portal IDE
                // use segment to find device
                device = devices.FirstOrDefault(d => d.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
                if (device != null)
                {
                    // If path is only the device name (no next segment), or next segment doesn't match,
                    // search within the device's device items for one that actually hosts a SoftwareContainer.
                    var scFromDeviceItems = FindFirstSoftwareContainer(device.DeviceItems, string.IsNullOrWhiteSpace(nextSegment) ? null : nextSegment);
                    if (scFromDeviceItems != null) return scFromDeviceItems;

                    // Otherwise fall back to the old behavior (exact next-segment match, non-recursive)
                    if (!string.IsNullOrWhiteSpace(nextSegment))
                    {
                        deviceItem = device.DeviceItems.FirstOrDefault(di => di.Name.Equals(nextSegment, StringComparison.OrdinalIgnoreCase));
                        softwareContainer = GetSoftwareContainerInDeviceItem(deviceItem, pathSegments, index + 1);
                        if (softwareContainer != null)
                        {
                            return softwareContainer;
                        }
                    }
                }

                // a hardware plc has a Device.Name = 'S7-1500/ET200MP-Station_1' or something like that, which is not visible in the TIA-Portal IDE
                // ignored segment for Device.Name and use it for DeviceItem.Name
                // IMPORTANT: multiple DeviceItems can share the same name (Unified HMI often does).
                // Prefer the one that actually has a SoftwareContainer service.
                var flatItems = devices.SelectMany(d => d.DeviceItems).ToList();
                var scFromFlat = FindFirstSoftwareContainer(flatItems, segment);
                if (scFromFlat != null) return scFromFlat;

                deviceItem = flatItems.FirstOrDefault(di => di.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
                if (deviceItem != null)
                {
                    return GetSoftwareContainerInDeviceItem(deviceItem, pathSegments, index);
                }

            }

            return null;
        }

        /// <summary>
        /// First exception swallowed during device-tree traversal ("location: ExceptionType: message"), or null.
        /// Stored on [ThreadStatic] because FindFirstSoftwareContainer is static and returns only SoftwareContainer?,
        /// letting upper layers report the real cause instead of blaming a valid path.
        /// </summary>
        [ThreadStatic]
        private static string? _deviceScanFirstError;

        /// <summary>
        /// Record only the first exception (later ones are usually cascading proxy failures).
        /// </summary>
        private static void RecordDeviceScanError(string where, Exception ex)
        {
            _deviceScanFirstError ??= $"{where}: {ex.GetType().Name}: {ex.Message}";
        }

        /// <summary>
        /// Diagnostic suffix for "PLC not found" messages; empty string when traversal succeeded cleanly.
        /// </summary>
        public string DeviceScanErrorSuffix()
        {
            var err = _deviceScanFirstError;
            return string.IsNullOrEmpty(err) ? string.Empty : " Device tree scan error: " + err;
        }

        private static SoftwareContainer? FindFirstSoftwareContainer(IEnumerable<DeviceItem> roots, string? preferName)
        {
            try
            {
                var stack = new Stack<DeviceItem>(roots?.Where(x => x != null) ?? Enumerable.Empty<DeviceItem>());
                while (stack.Count > 0)
                {
                    var it = stack.Pop();
                    if (it == null) continue;

                    var nameOk = string.IsNullOrWhiteSpace(preferName) || it.Name.Equals(preferName, StringComparison.OrdinalIgnoreCase);
                    if (nameOk)
                    {
                        try
                        {
                            var sc = it.GetService<SoftwareContainer>();
                            if (sc != null) return sc;
                        }
                        catch { }
                    }

                    try
                    {
                        if (it.DeviceItems != null)
                        {
                            foreach (var ch in it.DeviceItems)
                                if (ch != null) stack.Push(ch);
                        }
                    }
                    catch (Exception ex)
                    {
                        // Exception here silently prunes an entire subtree; continue other branches but record the cause.
                        RecordDeviceScanError("DeviceItems(" + (TryGetDeviceItemName(it) ?? "?") + ")", ex);
                    }
                }
            }
            catch (Exception ex)
            {
                // Exception here silently aborts the traversal; record the root cause.
                RecordDeviceScanError("DeviceTreeScan", ex);
            }
            return null;
        }

        /// <summary>
        /// Reads DeviceItem.Name safely for error diagnostics (reading Name can itself throw on invalidated proxies).
        /// </summary>
        private static string? TryGetDeviceItemName(DeviceItem item)
        {
            try { return item.Name; }
            catch { return null; }
        }

        private SoftwareContainer? GetSoftwareContainerInGroups(DeviceUserGroupComposition groups, string[] pathSegments, int index)
        {
            if (index >= pathSegments.Length)
                return null;

            string segment = pathSegments[index];
            SoftwareContainer? softwareContainer = null;

            if (groups != null)
            {
                var group = groups.FirstOrDefault(g => g.Name.Equals(segment));
                if (group != null)
                {
                    // when segment matched
                    softwareContainer = GetSoftwareContainerInDevices(group.Devices, pathSegments, index + 1);
                    if (softwareContainer != null)
                    {
                        return softwareContainer;
                    }

                    return GetSoftwareContainerInGroups(group.Groups, pathSegments, index + 1);
                }
            }

            return null;
        }

        private SoftwareContainer? GetSoftwareContainerInDeviceItem(DeviceItem deviceItem, string[] pathSegments, int index)
        {
            if (deviceItem != null)
            {
                // when segment matched
                if (index == pathSegments.Length - 1)
                {
                    // get from DeviceItem
                    var softwareContainer = deviceItem.GetService<SoftwareContainer>();
                    if (softwareContainer != null)
                    {
                        return softwareContainer;
                    }
                }
            }

            return null;
        }

        #endregion

        #region Get...ByPath

        private Device? GetDeviceByPath(string devicePath)
        {
            if (_project?.Devices == null || string.IsNullOrWhiteSpace(devicePath))
                return null;

            devicePath = devicePath.Trim();

            // Siemens hardware device names legitimately contain '/', e.g. "S7-1500/ET200MP station_1".
            // An exact full-name match must therefore win BEFORE we treat '/' as a path separator,
            // otherwise such devices are impossible to address (split -> bogus group lookup -> null).
            // Also accept the IDE-visible CPU name (a DeviceItem name, e.g. "SamplePLC"/"DemoPLC"), which differs
            // from the parent Device name (e.g. "S7-1200 station_1"); resolve it back to its owning Device.
            var allDevices = EnumerateAllDevices().ToList();
            var exact = allDevices.FirstOrDefault(d => d.Name.Equals(devicePath, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            var byItem = allDevices.FirstOrDefault(d => DeviceHasItemNamed(d.DeviceItems, devicePath));
            if (byItem != null) return byItem;

            var pathSegments = devicePath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (pathSegments.Length == 0)
            {
                return null;
            }

            // Try top-level device first
            if (pathSegments.Length == 1)
            {
                return _project.Devices.FirstOrDefault(d => d.Name.Equals(pathSegments[0], StringComparison.OrdinalIgnoreCase));
            }

            // Traverse device groups
            DeviceUserGroupComposition? groups = _project.DeviceGroups;
            DeviceUserGroup? group = groups?.FirstOrDefault(g => g.Name.Equals(pathSegments[0], StringComparison.OrdinalIgnoreCase));

            if (group == null)
            {
                return null;
            }

            for (int i = 1; i < pathSegments.Length; i++)
            {
                // Try to find device in current group
                var device = group.Devices.FirstOrDefault(d => d.Name.Equals(pathSegments[i], StringComparison.OrdinalIgnoreCase));
                if (device != null)
                {
                    return device;
                }

                // Try to find subgroup
                group = group.Groups.FirstOrDefault(g => g.Name.Equals(pathSegments[i], StringComparison.OrdinalIgnoreCase));
                if (group == null)
                {
                    break;
                }
            }

            return null;
        }

        // Enumerate every Device in the project, including those nested inside device groups.
        private IEnumerable<Device> EnumerateAllDevices()
        {
            if (_project?.Devices != null)
                foreach (Device d in _project.Devices) yield return d;
            foreach (var d in EnumerateGroupDevices(_project?.DeviceGroups)) yield return d;
        }

        private static IEnumerable<Device> EnumerateGroupDevices(DeviceUserGroupComposition? groups)
        {
            if (groups == null) yield break;
            foreach (var g in groups)
            {
                foreach (Device d in g.Devices) yield return d;
                foreach (var d in EnumerateGroupDevices(g.Groups)) yield return d;
            }
        }

        // True if the device contains a DeviceItem (CPU/module, at any nesting depth) with the given name.
        private static bool DeviceHasItemNamed(DeviceItemComposition? items, string name)
        {
            if (items == null) return false;
            foreach (DeviceItem it in items)
            {
                if (it.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
                if (DeviceHasItemNamed(it.DeviceItems, name)) return true;
            }
            return false;
        }

        private DeviceItem? GetDeviceItemByPath(string deviceItemPath)
        {
            if (_project == null || _project.Devices == null)
            {
                return null;
            }

            // Split the device path by '/' to get each device name  
            var pathSegments = deviceItemPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);

            DeviceItem? deviceItem = null;

            // initial devices and groups
            var devices = _project.Devices;
            var groups = _project.DeviceGroups;

            for (int index = 0; index < pathSegments.Length; index++)
            {
                deviceItem = GetDeviceItemFromDevice(pathSegments, devices, index, out var anchorMatched);

                // Intentionally lenient loop: allows callers to omit leading prefixes ("PLC_1/AI 2_1").
                // Window sliding must only happen when this segment doesn't match this level at all —
                // never after an anchor segment matched and a later segment failed (otherwise a typo
                // silently resolves to a parent device item).
                if (anchorMatched)
                {
                    return deviceItem;
                }

                if (deviceItem == null)
                {
                    // search in groups
                    var group = groups?.FirstOrDefault(g => g.Name.Equals(pathSegments[index], StringComparison.OrdinalIgnoreCase));
                    if (group != null)
                    {
                        devices = group.Devices;
                        if (devices != null)
                        {
                            // Discarding anchorMatched is intentional here: device groups can nest
                            // ("GroupA/GroupB/Device/Item"), so sliding into child groups is expected.
                            deviceItem = GetDeviceItemFromDevice(pathSegments, devices, index + 1, out _);
                        }

                        if (deviceItem != null)
                        {
                            return deviceItem;
                        }

                        // not found, but on the path
                        groups = group.Groups;
                        devices = group.Devices;
                    }
                }
                else
                {
                    return deviceItem;
                }
            }

            return deviceItem;
        }

        /// <param name="anchorMatched">
        /// Whether this level **claimed** pathSegments[index] (matched a Device or DeviceItem name).
        /// Returning null after claiming means a later segment does not exist; stop sliding.
        /// </param>

        /// <summary>
        /// Finds a child device item by name, **allowing names that contain '/'**
        /// (e.g. `DQ 16x24VDC/0.5A ST_1`, `AI 4xI 2-/4-wire ST_1`, `AQ 4xU/I ST_1`, `DI 6/DQ 4_1`; issue #33).
        /// Greedy longest-match from k = max down to 1 against the finite set of sibling names.
        /// </summary>
        private static DeviceItem? MatchChildByName(
            IEnumerable<DeviceItem>? children, string[] segments, int index, out int consumed)
        {
            consumed = 0;
            if (children == null || index >= segments.Length) return null;

            var list = children as IList<DeviceItem> ?? children.ToList();
            var maxSpan = segments.Length - index;
            for (var span = maxSpan; span >= 1; span--)
            {
                var candidate = string.Join("/", segments, index, span);
                foreach (var child in list)
                {
                    if (child != null && child.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                    {
                        consumed = span;
                        return child;
                    }
                }
            }
            return null;
        }

        private static DeviceItem? GetDeviceItemFromDevice(string[] pathSegments, DeviceComposition? devices, int index, out bool anchorMatched)
        {
            string segment = pathSegments[index];
            string nextSegment = index + 1 < pathSegments.Length ? pathSegments[index + 1] : string.Empty;

            anchorMatched = false;
            DeviceItem? deviceItem = null;

            // a pc based plc has a Device.Name = 'PC-System_1' or something like that, which is visible in the TIA-Portal IDE
            // use segment to find device
            var device = devices.FirstOrDefault(d => d.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
            if (device != null)
            {
                anchorMatched = true;
                if (string.IsNullOrWhiteSpace(nextSegment))
                {
                    deviceItem = device.DeviceItems.FirstOrDefault(di => di.Name.Equals(segment, StringComparison.OrdinalIgnoreCase))
                        ?? device.DeviceItems.FirstOrDefault();
                }
                else
                {
                    // Names may contain '/', so match greedily at each level.
                    deviceItem = MatchChildByName(device.DeviceItems, pathSegments, index + 1, out var used);
                    var nextIndex = index + 1 + used;
                    while (deviceItem != null && nextIndex < pathSegments.Length)
                    {
                        deviceItem = MatchChildByName(deviceItem.DeviceItems, pathSegments, nextIndex, out used);
                        if (used == 0) break;
                        nextIndex += used;
                    }
                }

            }

            // a hardware plc has a Device.Name = 'S7-1500/ET200MP-Station_1' or something like that, which is not visible in the TIA-Portal IDE
            if (device == null)
            {
                deviceItem = devices
                .SelectMany(d => d.DeviceItems)
                .FirstOrDefault(di => di.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));

                // Once claimed, finish matching all remaining segments so 'DemoPLC/NonExistent' never returns DemoPLC itself.
                if (deviceItem != null)
                {
                    anchorMatched = true;
                    var next = index + 1;
                    while (deviceItem != null && next < pathSegments.Length)
                    {
                        deviceItem = MatchChildByName(deviceItem.DeviceItems, pathSegments, next, out var used);
                        if (used == 0) break;
                        next += used;
                    }
                }
            }

            return deviceItem;
        }

        private PlcBlockGroup? GetPlcBlockGroupByPath(string softwarePath, string groupPath)
        {
            if (_project == null)
            {
                return null;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                if (plcSoftware?.BlockGroup == null)
                {
                    return null;
                }


                // Split the path by '/' to get each group name
                var groupNames = groupPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);

                PlcBlockGroup? currentGroup = plcSoftware.BlockGroup;

                // GetSoftwareTree labels the root user block group "Program blocks" (localized "Bloques de programa").
                // Callers naturally copy that full path, so skip a leading segment that denotes the root itself.
                var startIndex = 0;
                if (groupNames.Length > 0 &&
                    (groupNames[0].Equals("Program blocks", StringComparison.OrdinalIgnoreCase) ||
                     groupNames[0].Equals("Bloques de programa", StringComparison.OrdinalIgnoreCase)))
                {
                    startIndex = 1;
                }
                // "Software units/<unit>/..." starts in that unit's own block group (#55). Only when the
                // unit exists: a plain group that happens to be called "Software units" still resolves below.
                // Checked after the root label too: GetBlocksWithHierarchy lists the units under the root node
                // (#61), so a path built from that tree reads "Program blocks/Software units/<unit>/...".
                if (groupNames.Length > startIndex + 1 && IsSoftwareUnitsSegment(groupNames[startIndex]))
                {
                    var unit = GetPlcUnits(plcSoftware, out _).FirstOrDefault(u => u.Name.Equals(groupNames[startIndex + 1], StringComparison.OrdinalIgnoreCase));
                    if (unit?.BlockGroup != null)
                    {
                        currentGroup = unit.BlockGroup;
                        startIndex += 2;
                    }
                }

                for (var i = startIndex; i < groupNames.Length; i++)
                {
                    currentGroup = currentGroup.Groups.FirstOrDefault(g => g.Name.Equals(groupNames[i], StringComparison.OrdinalIgnoreCase));

                    if (currentGroup == null)
                    {
                        return null;
                    }
                }

                return currentGroup;
            }

            return null;
        }

        // ======================================================================
        // Block group operations: create (sub)groups + move a block into a group.
        // NOTE: TIA Openness has NO API to reparent an existing PlcBlock
        // (PlcBlock.Parent is read-only). So:
        //   - EnsurePlcBlockGroup: native, via PlcBlockUserGroupComposition.Create.
        //   - MoveBlockToGroup: export -> Delete -> import-into-group round-trip,
        //     so generated blocks can be organized into layer folders afterwards.
        // ======================================================================

        // Navigate the block-group tree by path, CREATING any missing user groups.
        // Returns the leaf group (or null if software not found). `created` lists the
        // group names that were newly created this call (for reporting / idempotency).
        public PlcBlockGroup? EnsurePlcBlockGroup(string softwarePath, string groupPath, out List<string> created)
        {
            created = new List<string>();
            if (IsProjectNull())
            {
                return null;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is not PlcSoftware plcSoftware || plcSoftware.BlockGroup == null)
            {
                return null;
            }

            var groupNames = groupPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);
            PlcBlockGroup currentGroup = plcSoftware.BlockGroup;
            foreach (var groupName in groupNames)
            {
                var next = currentGroup.Groups.FirstOrDefault(g => g.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase));
                if (next == null)
                {
                    next = currentGroup.Groups.Create(groupName);
                    created.Add(groupName);
                    _logger?.LogInformation($"Created PLC block group '{groupName}'");
                }
                currentGroup = next;
            }
            return currentGroup;
        }

        // Move an existing block (found anywhere by exact name) into targetGroupPath.
        // Implemented as export -> Delete -> import-into-group because Openness cannot
        // reparent a block. Prefers SIMATIC SD documents (.s7dcl, keeps comments);
        // falls back to SimaticML XML for mixed-language/STL blocks. Returns a summary.
        public string MoveBlockToGroup(string softwarePath, string blockName, string targetGroupPath, bool autoCreateGroup = true)
        {
            if (IsProjectNull())
            {
                throw new PortalException(PortalErrorCode.InvalidState, "No project is open in TIA Portal");
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is not PlcSoftware plcSoftware || plcSoftware.BlockGroup == null)
            {
                throw new PortalException(PortalErrorCode.NotFound, $"PlcSoftware not found at '{softwarePath}'");
            }

            // 1) find the block anywhere by exact name
            var all = new List<PlcBlock>();
            GetBlocksRecursive(plcSoftware.BlockGroup, all);
            var block = all.FirstOrDefault(b => b.Name.Equals(blockName, StringComparison.OrdinalIgnoreCase));
            if (block == null)
            {
                throw new PortalException(PortalErrorCode.NotFound, $"Block '{blockName}' not found in '{softwarePath}'");
            }

            // 2) ensure the target group exists
            var targetGroup = autoCreateGroup
                ? EnsurePlcBlockGroup(softwarePath, targetGroupPath, out _)
                : GetPlcBlockGroupByPath(softwarePath, targetGroupPath);
            if (targetGroup == null)
            {
                throw new PortalException(PortalErrorCode.NotFound,
                    $"Target block group '{targetGroupPath}' not found (set autoCreateGroup=true to create it)");
            }

            // already in the target group?
            if (ReferenceEquals(block.Parent, targetGroup))
            {
                return $"Block '{blockName}' already in group '{targetGroupPath}' (no move needed)";
            }

            // 3) export -> delete -> import into target group (no native reparent)
            var originalGroup = FindOwningBlockGroup(plcSoftware.BlockGroup, block.Name);
            var tempDir = Path.Combine(Path.GetTempPath(), "tia_mcp_move", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string method;
            // Between Delete() and a successful import the temp export is the ONLY copy of the block.
            // It used to be deleted in `finally` whatever happened, so a failed import lost the block.
            bool keepExport = false;
            try
            {
                bool usedDocs;
#if !TIA_V19
                try
                {
                    var exp = block.ExportAsDocuments(new DirectoryInfo(tempDir), blockName);
                    usedDocs = exp != null && exp.State == DocumentResultState.Success;
                }
                catch (EngineeringNotSupportedException)
                {
                    usedDocs = false; // mixed-language / STL -> fall back to XML
                }
#else
                usedDocs = false; // V19 uses SimaticML XML (S7DCL was added in V20)
#endif

                var xml = Path.Combine(tempDir, blockName + ".xml");
                if (!usedDocs)
                    block.Export(new FileInfo(xml), ExportOptions.None);
                method = usedDocs ? "documents(.s7dcl)" : "xml(SimaticML)";

                block.Delete();

                string? importError = null;
                try
                {
                    if (!ReimportMovedBlock(targetGroup, usedDocs, tempDir, blockName, xml))
                        importError = "the import returned no block";
                }
                catch (Exception ex)
                {
                    importError = ex.Message;
                }

                if (importError != null)
                {
                    string? restoreError = null;
                    if (originalGroup == null)
                    {
                        restoreError = "its original group could not be determined";
                    }
                    else
                    {
                        try
                        {
                            if (!ReimportMovedBlock(originalGroup, usedDocs, tempDir, blockName, xml))
                                restoreError = "the import returned no block";
                        }
                        catch (Exception ex)
                        {
                            restoreError = ex.Message;
                        }
                    }

                    if (restoreError == null)
                        throw new PortalException(PortalErrorCode.ImportFailed,
                            $"Move of '{blockName}' to '{targetGroupPath}' failed ({importError}, via {method}); "
                            + $"the block was restored to its original group '{originalGroup!.Name}'.");

                    keepExport = true;
                    throw new PortalException(PortalErrorCode.ImportFailed,
                        $"Move of '{blockName}' to '{targetGroupPath}' failed ({importError}, via {method}) and putting it back "
                        + $"also failed ({restoreError}). The block is no longer in the project. Its export is kept at '{tempDir}': "
                        + (usedDocs
                            ? $"recover it with ImportFromDocuments(softwarePath='{softwarePath}', groupPath='', importPath='{tempDir}', fileNameWithoutExtension='{blockName}')."
                            : $"recover it with ImportBlock(softwarePath='{softwarePath}', groupPath='', importPath='{xml}')."));
                }
            }
            finally
            {
                if (!keepExport)
                {
                    try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { /* best-effort cleanup */ }
                }
            }

            // 4) verify the block is now under the target group
            var verifyGroup = GetPlcBlockGroupByPath(softwarePath, targetGroupPath);
            var present = verifyGroup?.Blocks.FirstOrDefault(b => b.Name.Equals(blockName, StringComparison.OrdinalIgnoreCase)) != null;
            if (!present)
            {
                throw new PortalException(PortalErrorCode.ImportFailed,
                    $"Move of '{blockName}' to '{targetGroupPath}' could not be verified");
            }

            return $"Moved '{blockName}' to '{targetGroupPath}' via {method}";
        }

#if !TIA_V19
        private static bool ReimportMovedBlock(PlcBlockGroup group, bool usedDocs, string dir, string blockName, string xml)
        {
            if (usedDocs)
            {
                var res = group.Blocks.ImportFromDocuments(new DirectoryInfo(dir), blockName, ImportDocumentOptions.Override);
                return res != null && res.State == DocumentResultState.Success;
            }
            var imp = group.Blocks.Import(new FileInfo(xml), ImportOptions.Override);
            return imp != null && imp.Count > 0;
        }
#else
        private static bool ReimportMovedBlock(PlcBlockGroup group, bool usedDocs, string dir, string blockName, string xml)
        {
            var imp = group.Blocks.Import(new FileInfo(xml), ImportOptions.Override);
            return imp != null && imp.Count > 0;
        }
#endif

        /// <summary>The block group that directly holds the block named <paramref name="blockName"/>.</summary>
        private static PlcBlockGroup? FindOwningBlockGroup(PlcBlockGroup group, string blockName)
        {
            foreach (var composition in group.Blocks)
                if (composition is PlcBlock b && string.Equals(b.Name, blockName, StringComparison.OrdinalIgnoreCase))
                    return group;
            foreach (var sub in group.Groups)
            {
                var found = FindOwningBlockGroup(sub, blockName);
                if (found != null) return found;
            }
            return null;
        }

        private PlcTypeGroup? GetPlcTypeGroupByPath(string softwarePath, string groupPath)
        {
            if (_project == null)
            {
                return null;
            }

            var softwareContainer = GetSoftwareContainer(softwarePath);
            if (softwareContainer?.Software is PlcSoftware plcSoftware)
            {
                if (plcSoftware?.TypeGroup == null)
                {
                    return null;
                }

                var groupNames = groupPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);

                PlcTypeGroup? currentGroup = plcSoftware.TypeGroup;

                // "Software units/<unit>/..." starts in that unit's own type group (#62), same rule as blocks (#55):
                // only when the unit exists, so a plain group called "Software units" still resolves below.
                var startIndex = 0;
                if (groupNames.Length > 1 && IsSoftwareUnitsSegment(groupNames[0]))
                {
                    var unit = GetPlcUnits(plcSoftware, out _).FirstOrDefault(u => u.Name.Equals(groupNames[1], StringComparison.OrdinalIgnoreCase));
                    if (unit?.TypeGroup != null)
                    {
                        currentGroup = unit.TypeGroup;
                        startIndex = 2;
                    }
                }

                foreach (var groupName in groupNames.Skip(startIndex))
                {
                    currentGroup = currentGroup.Groups.FirstOrDefault(g => g.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase));

                    if (currentGroup == null)
                    {
                        return null;
                    }
                }

                return currentGroup;
            }

            return null;
        }

        private string GetPlcBlockGroupPath(PlcBlockGroup group)
        {
            if (group == null)
            {
                return string.Empty;
            }

            PlcBlockGroup? nullableGroup = group;
            var path = group.Name;

            while (nullableGroup != null && nullableGroup.Parent != null)
            {
                try
                {
                    //group = (PlcBlockGroup) group.Parent;
                    if (group is PlcBlockSystemGroup systemGroup)
                    {
                        // do not get parent for system group
                        break;
                    }

                    nullableGroup = nullableGroup.Parent as PlcBlockGroup;
                }
                catch (Exception)
                {
                    // Handle any exceptions that may occur while accessing the parent
                    break;
                }

                if (nullableGroup != null)
                {
                    path = $"{nullableGroup.Name}/{path}";
                }
            }

            return path;
        }

        private string GetPlcTypeGroupPath(PlcTypeGroup group)
        {
            if (group == null)
            {
                return string.Empty;
            }

            PlcTypeGroup? nullableGroup = group;
            var path = group.Name;

            while (nullableGroup != null && nullableGroup.Parent != null)
            {
                try
                {
                    //group = (PlcTypeGroup) group.Parent;
                    if (group is PlcTypeSystemGroup systemGroup)
                    {
                        // do not get parent for system group
                        break;
                    }

                    nullableGroup = nullableGroup.Parent as PlcTypeGroup;
                }
                catch (Exception)
                {
                    // Handle any exceptions that may occur while accessing the parent
                    break;
                }

                if (nullableGroup != null)
                {
                    path = $"{nullableGroup.Name}/{path}";
                }
            }

            return path;
        }

        #endregion

        #region GetRecursive ...

        private bool GetDevicesRecursive(DeviceUserGroup group, List<Device> list, string regexName = "")
        {
            var anySuccess = false;

            foreach (var composition in group.Devices)
            {
                if (composition is Device device)
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(regexName) && !Regex.IsMatch(device.Name, regexName, RegexOptions.IgnoreCase))
                        {
                            continue; // Skip this device if it doesn't match the pattern
                        }
                    }
                    catch (Exception)
                    {
                        // Invalid regex pattern, skip this device
                        continue;
                    }

                    list.Add(device);

                    anySuccess = true;
                }
            }

            foreach (var subgroup in group.Groups)
            {
                anySuccess = GetDevicesRecursive(subgroup, list, regexName);
            }

            return anySuccess;
        }

        // Removed unused bool anySuccess return value (was overwritten per subgroup and discarded by callers).
        private void GetBlocksRecursive(PlcBlockGroup group, List<PlcBlock> list, string regexName = "")
        {
            // Compile regex once up front so invalid patterns fail cleanly instead of yielding an empty list.
            // Compiled once for the whole walk, not once per group level.
            CollectBlocks(group, list, CompileNameFilterOrThrow(regexName));
        }

        private static void CollectBlocks(PlcBlockGroup group, List<PlcBlock> list, Regex? filter)
        {
            foreach (var composition in group.Blocks)
            {
                if (composition is PlcBlock block)
                {
                    if (filter != null && !filter.IsMatch(block.Name))
                    {
                        continue; // Skip this block if it doesn't match the pattern
                    }

                    list.Add(block);
                }
            }

            foreach (var subgroup in group.Groups)
            {
                CollectBlocks(subgroup, list, filter);
            }
        }

        /// <summary>
        /// Compiles regexName into a Regex (empty = no filter, returns null). Throws immediately on invalid patterns.
        /// </summary>
        private static Regex? CompileNameFilterOrThrow(string regexName)
        {
            if (string.IsNullOrEmpty(regexName)) return null;
            try
            {
                return new Regex(regexName, RegexOptions.IgnoreCase);
            }
            catch (ArgumentException ex)
            {
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"regexName '{regexName}' is not a valid regular expression: {ex.Message}. "
                    + "Pass an empty string to list everything, or escape the special characters.",
                    null, ex);
            }
        }

        // Same as GetBlocksRecursive: removed unused overwritten bool return value.
        private void GetTypesRecursive(PlcTypeGroup group, List<PlcType> list, string regexName = "")
        {
            CollectTypes(group, list, CompileNameFilterOrThrow(regexName));
        }

        private static void CollectTypes(PlcTypeGroup group, List<PlcType> list, Regex? filter)
        {
            foreach (var composition in group.Types)
            {
                if (composition is PlcType type)
                {
                    if (filter != null && !filter.IsMatch(type.Name))
                    {
                        continue; // Skip this type if it doesn't match the pattern
                    }

                    list.Add(type);
                }
            }

            foreach (PlcTypeGroup subgroup in group.Groups)
            {
                CollectTypes(subgroup, list, filter);
            }
        }

        #region meta (reflection helpers)

        private object? ResolveObject(string objectKind, string objectPath, string softwarePath)
        {
            if (IsProjectNull()) return null;

            switch ((objectKind ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "project":
                    return _project;

                case "portal":
                    return _portal;

                case "device":
                    return GetDevice(objectPath);

                case "deviceitem":
                case "device_item":
                case "device-item":
                    return GetDeviceItem(objectPath);

                case "software":
                case "plcsoftware":
                case "plc_software":
                case "plc-software":
                {
                    // PLC first
                    var plcsw = GetPlcSoftware(objectPath);
                    if (plcsw != null) return plcsw;
                    // HMI fallback (Unified / Classic) so DescribeObject/InvokeObject work on HMI too
                    try
                    {
                        var sc = GetSoftwareContainer(objectPath);
                        if (sc?.Software != null) return sc.Software;
                    }
                    catch { }
                    return null;
                }

                case "hmi":
                case "hmisoftware":
                case "hmi_software":
                case "hmi-software":
                {
                    try
                    {
                        var sc = GetSoftwareContainer(objectPath);
                        if (sc?.Software != null) return sc.Software;
                    }
                    catch { }
                    return null;
                }

                case "block":
                    if (string.IsNullOrWhiteSpace(softwarePath)) return null;
                    return GetBlock(softwarePath, objectPath);

                case "type":
                    if (string.IsNullOrWhiteSpace(softwarePath)) return null;
                    return GetType(softwarePath, objectPath);

                case "hmiscreen":
                case "hmi_screen":
                case "hmi-screen":
                {
                    // objectPath: "HMI_RT_1:Main"
                    var parts = (objectPath ?? "").Split(new[] { ':' }, 2);
                    if (parts.Length != 2) return null;
                    var swPath = parts[0];
                    var screenName = parts[1];
                    var sc = GetSoftwareContainer(swPath);
                    if (sc?.Software == null) return null;
                    return TryFindScreenByName(sc.Software, screenName);
                }

                case "hmitagtable":
                case "hmi_tagtable":
                case "hmi-tagtable":
                {
                    // objectPath: "HMI_RT_1:Default tag table"
                    var parts = (objectPath ?? "").Split(new[] { ':' }, 2);
                    if (parts.Length != 2) return null;
                    var swPath = parts[0];
                    var tableName = parts[1];
                    var sc = GetSoftwareContainer(swPath);
                    if (sc?.Software == null) return null;
                    return TryFindByNameInCollection(sc.Software, new[] { "TagTables" }, tableName);
                }

                case "hmitag":
                case "hmi_tag":
                case "hmi-tag":
                {
                    // objectPath: "HMI_RT_1:Default tag table:StartPB"
                    var parts = (objectPath ?? "").Split(new[] { ':' }, 3);
                    if (parts.Length != 3) return null;
                    var swPath = parts[0];
                    var tableName = parts[1];
                    var tagName = parts[2];
                    var sc = GetSoftwareContainer(swPath);
                    if (sc?.Software == null) return null;
                    var table = TryFindByNameInCollection(sc.Software, new[] { "TagTables" }, tableName);
                    if (table == null) return null;
                    var tagsComp = table.GetType().GetProperty("Tags")?.GetValue(table);
                    if (tagsComp == null) return null;
                    try
                    {
                        if (tagsComp is System.Collections.IEnumerable en)
                        {
                            foreach (var it in en)
                            {
                                var n = TryGetName(it);
                                if (!string.IsNullOrWhiteSpace(n) &&
                                    string.Equals(n!.Trim(), tagName, StringComparison.OrdinalIgnoreCase))
                                {
                                    return it;
                                }
                            }
                        }
                    }
                    catch { }
                    // Removed dead fallback TryFindByNameInCollection(tagsComp, Array.Empty<string>(), ...) (empty hints always returned null).
                    return null;
                }

                case "hmiconnection":
                case "hmi_connection":
                case "hmi-connection":
                {
                    // objectPath: "HMI_RT_1:HMI_Connection_1"
                    var parts = (objectPath ?? "").Split(new[] { ':' }, 2);
                    if (parts.Length != 2) return null;
                    var swPath = parts[0];
                    var connectionName = parts[1];
                    var sc = GetSoftwareContainer(swPath);
                    if (sc?.Software == null) return null;
                    var conns = TryGetPropertyValue(sc.Software, "Connections");
                    if (conns == null) return null;
                    // Removed dead ?? TryFindByNameInCollection(conns, Array.Empty<string>(), ...).
                    return FindExistingByName(conns, connectionName);
                }

                case "hmiscreenitem":
                case "hmi_screenitem":
                case "hmi-screenitem":
                case "hmiscreen_item":
                case "hmi_screen_item":
                case "hmi-screen-item":
                {
                    // objectPath: "HMI_RT_1:Main:BTN_Start"
                    var parts = (objectPath ?? "").Split(new[] { ':' }, 3);
                    if (parts.Length != 3) return null;
                    var swPath = parts[0];
                    var screenName = parts[1];
                    var itemName = parts[2];
                    var sc = GetSoftwareContainer(swPath);
                    if (sc?.Software == null) return null;
                    var screen = TryFindScreenByName(sc.Software, screenName);
                    if (screen == null) return null;
                    var itemsComp = screen.GetType().GetProperty("ScreenItems")?.GetValue(screen);
                    if (itemsComp == null) return null;
                    try
                    {
                        if (itemsComp is System.Collections.IEnumerable en)
                        {
                            foreach (var it in en)
                            {
                                var n = TryGetName(it);
                                if (!string.IsNullOrWhiteSpace(n) &&
                                    string.Equals(n!.Trim(), itemName, StringComparison.OrdinalIgnoreCase))
                                {
                                    return it;
                                }
                            }
                        }
                    }
                    catch { }
                    return null;
                }

                default:
                    return null;
            }
        }

        private static string? TryGetName(object? o)
        {
            if (o == null) return null;
            try
            {
                var t = o.GetType();
                var p = t.GetProperty("Name", BindingFlags.Public | BindingFlags.Instance);
                var v = p?.GetValue(o);
                return v?.ToString();
            }
            catch
            {
                return null;
            }
        }

        private static IEnumerable<ModelContextProtocol.ObjectMember> DescribeMembers(object o, int maxMembers)
        {
            var t = o.GetType();
            var list = new List<ModelContextProtocol.ObjectMember>();

            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length != 0) continue;
                list.Add(new ModelContextProtocol.ObjectMember
                {
                    Kind = "Property",
                    Name = p.Name,
                    Type = p.PropertyType.FullName ?? p.PropertyType.Name
                });
                if (list.Count >= maxMembers) return list;
            }

            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (m.IsSpecialName) continue;
                var ps = m.GetParameters();
                var sig = $"{m.Name}({string.Join(", ", ps.Select(x => $"{x.ParameterType.Name} {x.Name}"))}) -> {m.ReturnType.Name}";
                list.Add(new ModelContextProtocol.ObjectMember
                {
                    Kind = "Method",
                    Name = m.Name,
                    Type = m.ReturnType.FullName ?? m.ReturnType.Name,
                    Signature = sig
                });
                if (list.Count >= maxMembers) return list;
            }

            return list;
        }

        private static object? GetPropertyPathValue(object root, string propertyPath)
        {
            try { return HmiAccess.ReadPath(root, propertyPath); }
            catch (Exception ex) when (ex is MissingMemberException || ex is ArgumentException)
            {
                throw new PortalException(PortalErrorCode.NotFound, ex.Message, inner: ex);
            }
        }

        public ModelContextProtocol.ResponseObjectDescribe DescribeObject(string objectKind, string objectPath, string softwarePath = "", int maxMembers = 200)
        {
            var o = ResolveObject(objectKind, objectPath, softwarePath);
            if (o == null)
            {
                // "Not found" must fail explicitly so callers probing paths don't mistake a wrong path for an empty object.
                throw new PortalException(PortalErrorCode.NotFound,
                    $"{objectKind} '{objectPath}' not found. Resolve the exact path first "
                    + "(GetProjectTree / GetDeviceItemTree / GetSoftwareTree / GetBlocksWithHierarchy); "
                    + "for objectKind=Block/Type also pass softwarePath.");
            }

            return new ModelContextProtocol.ResponseObjectDescribe
            {
                Message = "OK",
                ObjectKind = objectKind,
                ObjectPath = objectPath,
                TypeName = o.GetType().FullName ?? o.GetType().Name,
                Members = DescribeMembers(o, Math.Max(10, Math.Min(2000, maxMembers))).ToList()
            };
        }

        public ModelContextProtocol.ResponseObjectDescribe DescribeObjectProperty(string objectKind, string objectPath, string propertyPath, string softwarePath = "", int maxMembers = 200)
        {
            var o = ResolveObject(objectKind, objectPath, softwarePath);
            if (o == null)
            {
                // "Not found" must fail explicitly so callers probing paths don't mistake a wrong path for an empty object.
                throw new PortalException(PortalErrorCode.NotFound,
                    $"{objectKind} '{objectPath}' not found. Resolve the exact path first "
                    + "(GetProjectTree / GetDeviceItemTree / GetSoftwareTree / GetBlocksWithHierarchy); "
                    + "for objectKind=Block/Type also pass softwarePath.");
            }

            var v = GetPropertyPathValue(o, propertyPath);
            if (v == null)
            {
                return new ModelContextProtocol.ResponseObjectDescribe
                {
                    Message = "Property resolved to null",
                    ObjectKind = objectKind,
                    ObjectPath = $"{objectPath}.{propertyPath}",
                    TypeName = null,
                    Members = Array.Empty<ModelContextProtocol.ObjectMember>()
                };
            }

            return new ModelContextProtocol.ResponseObjectDescribe
            {
                Message = "OK",
                ObjectKind = objectKind,
                ObjectPath = $"{objectPath}.{propertyPath}",
                TypeName = v.GetType().FullName ?? v.GetType().Name,
                Members = DescribeMembers(v, Math.Max(10, Math.Min(2000, maxMembers))).ToList()
            };
        }

        public ModelContextProtocol.ResponseObjectValue GetObjectProperty(string objectKind, string objectPath, string propertyPath, string softwarePath = "")
        {
            var o = ResolveObject(objectKind, objectPath, softwarePath);
            if (o == null)
            {
                // "Not found" must fail explicitly so callers probing paths don't mistake a wrong path for an empty object.
                throw new PortalException(PortalErrorCode.NotFound,
                    $"{objectKind} '{objectPath}' not found. Resolve the exact path first "
                    + "(GetProjectTree / GetDeviceItemTree / GetSoftwareTree / GetBlocksWithHierarchy); "
                    + "for objectKind=Block/Type also pass softwarePath.");
            }

            var v = GetPropertyPathValue(o, propertyPath);
            var vt = v?.GetType();

            object? outValue = v;
            if (v is IEnumerable enumerable && v is not string)
            {
                var items = new List<string>();
                foreach (var it in enumerable)
                {
                    if (it == null) continue;
                    items.Add(TryGetName(it) ?? it.ToString() ?? "");
                    if (items.Count >= 200) break;
                }
                outValue = items;
            }

            return new ModelContextProtocol.ResponseObjectValue
            {
                Message = v == null ? "Property resolved to null" : "OK",
                ObjectKind = objectKind,
                ObjectPath = objectPath,
                ValueType = vt?.FullName ?? (v == null ? null : v.GetType().Name),
                Value = outValue
            };
        }

        public ModelContextProtocol.ResponseObjectChildren ListObjectChildren(string objectKind, string objectPath, string collectionProperty, string softwarePath = "", int limit = 200)
        {
            var o = ResolveObject(objectKind, objectPath, softwarePath);
            if (o == null)
            {
                // "Not found" must fail explicitly so callers probing paths don't mistake a wrong path for an empty object.
                throw new PortalException(PortalErrorCode.NotFound,
                    $"{objectKind} '{objectPath}' not found. Resolve the exact path first "
                    + "(GetProjectTree / GetDeviceItemTree / GetSoftwareTree / GetBlocksWithHierarchy); "
                    + "for objectKind=Block/Type also pass softwarePath.");
            }

            var v = GetPropertyPathValue(o, collectionProperty);
            if (v is not IEnumerable enumerable || v is string)
            {
                return new ModelContextProtocol.ResponseObjectChildren
                {
                    Message = "Collection not found or not enumerable",
                    ObjectKind = objectKind,
                    ObjectPath = objectPath,
                    Collection = collectionProperty,
                    Items = Array.Empty<string>()
                };
            }

            var items = new List<string>();
            foreach (var it in enumerable)
            {
                if (it == null) continue;
                items.Add(TryGetName(it) ?? it.ToString() ?? "");
                if (items.Count >= Math.Max(1, Math.Min(2000, limit))) break;
            }

            return new ModelContextProtocol.ResponseObjectChildren
            {
                Message = "OK",
                ObjectKind = objectKind,
                ObjectPath = objectPath,
                Collection = collectionProperty,
                Items = items
            };
        }

        private static ModelContextProtocol.ResponseObjectValue InvokeOnInstance(object instance, string resultKind, string resultPath, string methodName, JsonArray? args, bool allowWrite)
        {
            var hardDenyReason = GetHardDeniedReflectionReason(instance, resultKind, resultPath, methodName);
            if (!string.IsNullOrWhiteSpace(hardDenyReason))
            {
                return new ModelContextProtocol.ResponseObjectValue
                {
                    Message = hardDenyReason,
                    ObjectKind = resultKind,
                    ObjectPath = resultPath
                };
            }

            // The read-only allowlist lives in ModelContextProtocol/ReflectionInvokeSafety.cs so it
            // can be tested offline. GetAttributes belongs on it: it reads several attributes in one
            // round trip and writes nothing, and refusing it left one call per attribute as the only
            // route — thousands of calls to read one HMI.
            if (!allowWrite && !ModelContextProtocol.ReflectionInvokeSafety.IsReadOnlyMethod(methodName))
            {
                return new ModelContextProtocol.ResponseObjectValue
                {
                    // Per-call gate only. The old text "read-only mode" read like an engine-wide mode and sent a
                    // user (#55) looking for a setting that was not the cause.
                    Message = $"Method '{methodName}' was NOT invoked: this call has allowWrite=false, and with allowWrite=false only " +
                              "ToString / GetAttribute / GetAttributes / GetAttributeInfos may be invoked. " +
                              "This is a per-call restriction of this tool, not an engine-wide read-only mode. " +
                              "To read a property use GetObjectProperty; for PLC software units use GetSoftwareUnits; " +
                              "to invoke any other method pass allowWrite=true.",
                    ObjectKind = resultKind,
                    ObjectPath = resultPath
                };
            }

            // A nested array is ONE argument and becomes a string list (GetAttributes(names) is
            // unusable otherwise); scalars keep their JSON type, as before.
            var argValues = ModelContextProtocol.ReflectionInvokeSafety.ToArgValues(args);

            try
            {
                var t = instance.GetType();
                var methods = t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .Where(m => !m.IsSpecialName && m.Name.Equals(methodName, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                // By parameter TYPE, not just count: GetAttributes has two overloads that both take
                // exactly one parameter, so counting alone lands on whichever is declared first.
                MethodInfo? mi = ModelContextProtocol.ReflectionInvokeSafety.SelectOverload(methods, argValues);
                if (mi == null)
                {
                    return new ModelContextProtocol.ResponseObjectValue
                    {
                        Message = "Method not found (signature mismatch)",
                        ObjectKind = resultKind,
                        ObjectPath = resultPath
                    };
                }

                var ps = mi.GetParameters();
                var converted = new object?[ps.Length];
                for (int i = 0; i < ps.Length; i++)
                {
                    var av = argValues[i];
                    if (av == null) { converted[i] = null; continue; }
                    var pt = ps[i].ParameterType;
                    if (pt == typeof(object)
                        && methodName.Equals("SetAttribute", StringComparison.OrdinalIgnoreCase)
                        && i == 1
                        && argValues.Count >= 2
                        && argValues[0] is string attrName)
                    {
                        var oldValue = instance.GetType()
                            .GetMethod("GetAttribute", new[] { typeof(string) })
                            ?.Invoke(instance, new object[] { attrName });
                        converted[i] = oldValue == null ? av : CoerceReflectionValue(av, oldValue.GetType());
                        continue;
                    }
                    converted[i] = ModelContextProtocol.ReflectionInvokeSafety.ConvertArgument(pt, av);
                }

                var result = mi.Invoke(instance, converted);

                object? outValue = result;
                if (result is IEnumerable enumerable && result is not string)
                {
                    var items = new List<string>();
                    foreach (var it in enumerable)
                    {
                        if (it == null) continue;
                        items.Add(TryGetName(it) ?? it.ToString() ?? "");
                        if (items.Count >= 200) break;
                    }
                    outValue = items;
                }

                return new ModelContextProtocol.ResponseObjectValue
                {
                    Message = "OK",
                    ObjectKind = resultKind,
                    ObjectPath = resultPath,
                    ValueType = result?.GetType().FullName ?? (result == null ? null : result.GetType().Name),
                    Value = outValue
                };
            }
            catch (TargetInvocationException tie)
            {
                return new ModelContextProtocol.ResponseObjectValue
                {
                    Message = tie.InnerException?.Message ?? tie.Message,
                    ObjectKind = resultKind,
                    ObjectPath = resultPath
                };
            }
            catch (Exception ex)
            {
                return new ModelContextProtocol.ResponseObjectValue
                {
                    Message = ex.Message,
                    ObjectKind = resultKind,
                    ObjectPath = resultPath
                };
            }
        }

        private static string? GetHardDeniedReflectionReason(object instance, string resultKind, string resultPath, string methodName)
        {
            var instanceType = instance.GetType().FullName ?? instance.GetType().Name;
            var haystack = string.Join(" ", instanceType, resultKind ?? "", resultPath ?? "", methodName ?? "");

            if (haystack.IndexOf("Force", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Denied by safety policy: force-table and force-related operations are not exposed through this MCP server.";
            }

            var isOnlineMonitorSurface =
                haystack.IndexOf("Online", StringComparison.OrdinalIgnoreCase) >= 0 ||
                haystack.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                haystack.IndexOf("Watch", StringComparison.OrdinalIgnoreCase) >= 0;

            if (!isOnlineMonitorSurface)
            {
                return null;
            }

            var mutatingPrefixes = new[]
            {
                "Set",
                "Write",
                "Create",
                "Delete",
                "Remove",
                "Import",
                "Add",
                "Insert",
                "Update",
                "Modify",
                "GoOnline",
                "GoOffline",
                "Download",
                "Activate",
                "Start",
                "Stop"
            };

            if (mutatingPrefixes.Any(p => (methodName ?? "").StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            {
                return "Denied by safety policy: online/watch/monitor surfaces are read-only. The MCP server may read current status only and must not modify watch-table objects or PLC values.";
            }

            return null;
        }

        public ModelContextProtocol.ResponseObjectValue InvokeObject(string objectKind, string objectPath, string methodName, JsonArray? args = null, string softwarePath = "", bool allowWrite = false)
        {
            var o = ResolveObject(objectKind, objectPath, softwarePath);
            if (o == null)
            {
                // "Not found" must fail explicitly so callers probing paths don't mistake a wrong path for an empty object.
                throw new PortalException(PortalErrorCode.NotFound,
                    $"{objectKind} '{objectPath}' not found. Resolve the exact path first "
                    + "(GetProjectTree / GetDeviceItemTree / GetSoftwareTree / GetBlocksWithHierarchy); "
                    + "for objectKind=Block/Type also pass softwarePath.");
            }
            return InvokeOnInstance(o, objectKind, objectPath, methodName, args, allowWrite);
        }

        private static Type? FindTypeBySuffix(string typeSuffix)
        {
            if (string.IsNullOrWhiteSpace(typeSuffix)) return null;
            var suf = typeSuffix.Trim();

            return ScanLoadedTypes("suffix:" + suf.ToLowerInvariant(), t =>
            {
                var n = t.FullName ?? t.Name;
                return n.EndsWith(suf, StringComparison.OrdinalIgnoreCase) || t.Name.EndsWith(suf, StringComparison.OrdinalIgnoreCase);
            });
        }

        // A whole-AppDomain GetTypes() walk touches every type in the loaded Siemens.Engineering
        // assemblies (tens of thousands) and used to run on every call that resolves a type by
        // name. Found types are cached; a miss is not, because the assembly that defines the type
        // may simply not be loaded yet.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Type> _typeScanCache =
            new System.Collections.Concurrent.ConcurrentDictionary<string, Type>(StringComparer.Ordinal);

        private static Type? ScanLoadedTypes(string cacheKey, Func<Type, bool> match)
        {
            if (_typeScanCache.TryGetValue(cacheKey, out var hit)) return hit;

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch { continue; }

                foreach (var t in types)
                {
                    if (!match(t)) continue;
                    _typeScanCache[cacheKey] = t;
                    return t;
                }
            }

            return null;
        }

        private static object? TryGetService(object target, Type serviceType)
        {
            try
            {
                var t = target.GetType();
                var mi = t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "GetService" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
                if (mi == null) return null;

                var g = mi.MakeGenericMethod(serviceType);
                return g.Invoke(target, null);
            }
            catch
            {
                return null;
            }
        }

        public ModelContextProtocol.ResponseObjectDescribe DescribeService(string objectKind, string objectPath, string serviceTypeSuffix, string softwarePath = "", int maxMembers = 200)
        {
            if ((serviceTypeSuffix ?? string.Empty).IndexOf("Force", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new ModelContextProtocol.ResponseObjectDescribe
                {
                    Message = "Denied by safety policy: force-related services are not exposed through this MCP server.",
                    ObjectKind = objectKind,
                    ObjectPath = objectPath,
                    TypeName = null,
                    Members = Array.Empty<ModelContextProtocol.ObjectMember>()
                };
            }

            var o = ResolveObject(objectKind, objectPath, softwarePath);
            if (o == null)
            {
                // "Not found" must fail explicitly so callers probing paths don't mistake a wrong path for an empty object.
                throw new PortalException(PortalErrorCode.NotFound,
                    $"{objectKind} '{objectPath}' not found. Resolve the exact path first "
                    + "(GetProjectTree / GetDeviceItemTree / GetSoftwareTree / GetBlocksWithHierarchy); "
                    + "for objectKind=Block/Type also pass softwarePath.");
            }

            var st = FindTypeBySuffix(serviceTypeSuffix!);
            if (st == null)
            {
                return new ModelContextProtocol.ResponseObjectDescribe
                {
                    Message = "Service type not found",
                    ObjectKind = objectKind,
                    ObjectPath = objectPath,
                    TypeName = null,
                    Members = Array.Empty<ModelContextProtocol.ObjectMember>()
                };
            }

            var svc = TryGetService(o, st);
            if (svc == null)
            {
                return new ModelContextProtocol.ResponseObjectDescribe
                {
                    Message = "GetService failed (service not available for this object)",
                    ObjectKind = objectKind,
                    ObjectPath = objectPath,
                    TypeName = st.FullName ?? st.Name,
                    Members = Array.Empty<ModelContextProtocol.ObjectMember>()
                };
            }

            return new ModelContextProtocol.ResponseObjectDescribe
            {
                Message = "OK",
                ObjectKind = "Service",
                ObjectPath = $"{objectKind}:{objectPath}::{serviceTypeSuffix}",
                TypeName = svc.GetType().FullName ?? svc.GetType().Name,
                Members = DescribeMembers(svc, Math.Max(10, Math.Min(2000, maxMembers))).ToList()
            };
        }

        public ModelContextProtocol.ResponseObjectValue InvokeService(string objectKind, string objectPath, string serviceTypeSuffix, string methodName, JsonArray? args = null, string softwarePath = "", bool allowWrite = false)
        {
            if ((serviceTypeSuffix ?? string.Empty).IndexOf("Force", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new ModelContextProtocol.ResponseObjectValue
                {
                    Message = "Denied by safety policy: force-related services are not exposed through this MCP server.",
                    ObjectKind = objectKind,
                    ObjectPath = objectPath
                };
            }

            var o = ResolveObject(objectKind, objectPath, softwarePath);
            if (o == null)
            {
                // "Not found" must fail explicitly so callers probing paths don't mistake a wrong path for an empty object.
                throw new PortalException(PortalErrorCode.NotFound,
                    $"{objectKind} '{objectPath}' not found. Resolve the exact path first "
                    + "(GetProjectTree / GetDeviceItemTree / GetSoftwareTree / GetBlocksWithHierarchy); "
                    + "for objectKind=Block/Type also pass softwarePath.");
            }

            var st = FindTypeBySuffix(serviceTypeSuffix!);
            if (st == null)
            {
                return new ModelContextProtocol.ResponseObjectValue
                {
                    Message = "Service type not found",
                    ObjectKind = objectKind,
                    ObjectPath = objectPath
                };
            }

            var svc = TryGetService(o, st);
            if (svc == null)
            {
                return new ModelContextProtocol.ResponseObjectValue
                {
                    Message = "GetService failed (service not available for this object)",
                    ObjectKind = objectKind,
                    ObjectPath = objectPath
                };
            }

            var svcPath = $"{objectKind}:{objectPath}::{serviceTypeSuffix}";
            return InvokeOnInstance(svc, "Service", svcPath, methodName, args, allowWrite);
        }

        #endregion

        #endregion

        #endregion
    }
}
