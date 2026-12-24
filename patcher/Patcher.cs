using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;
using Mono.Cecil;
using PeglinModHub.Core;

namespace PeglinModHub.Patcher
{
    /// <summary>
    /// Runs before BepInEx loads any mod and carries out the changes made on the Mods screen. It's a BepInEx patcher
    /// only for that timing: it patches nothing.
    /// </summary>
    public static class StartupChanges
    {
        /// <summary>BepInEx only accepts a patcher with this property and <see cref="Patch"/>.</summary>
        public static IEnumerable<string> TargetDLLs => new string[0];

        public static void Patch(AssemblyDefinition assembly)
        {
        }

        public static void Initialize()
        {
            ManualLogSource log = Logger.CreateLogSource("PeglinModHub");
            try
            {
                foreach (ChangeResult r in PendingChanges.ApplySaved(Paths.BepInExRootPath))
                {
                    if (r.Error == null) log.LogInfo($"{r.Kind}: {r.Label}.");
                    else log.LogError($"{r.Kind} of {r.Label} failed and was undone: {r.Error}");
                }
            }
            catch (Exception e)
            {
                log.LogError($"Couldn't apply the changes from the Mods screen: {e}");
            }
            finally
            {
                Logger.Sources.Remove(log);
            }
        }
    }
}
