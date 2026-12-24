using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace PeglinModHub.Core
{
    /// <summary>
    /// Checks a mod against the installed game: every class, method and field of Peglin's that the mod's code uses must
    /// still exist. It can't see names a mod looks up as text, so a pass isn't a promise.
    /// </summary>
    public sealed class GameCheck : IDisposable
    {
        private readonly DefaultAssemblyResolver _resolver = new DefaultAssemblyResolver();
        private readonly HashSet<string> _gameAssemblies;

        /// <param name="gameAssemblies">Names of the game's own assemblies, such as Assembly-CSharp.</param>
        /// <param name="searchFolders">Where to find them and what they build on.</param>
        public GameCheck(IEnumerable<string> gameAssemblies, params string[] searchFolders)
        {
            _gameAssemblies = new HashSet<string>(gameAssemblies);
            foreach (string folder in _resolver.GetSearchDirectories()) _resolver.RemoveSearchDirectory(folder);
            foreach (string folder in searchFolders) _resolver.AddSearchDirectory(folder);
        }

        /// <summary>The parts of the game the DLLs use that no longer exist; empty when all is well.</summary>
        public List<string> Missing(IEnumerable<string> dlls)
        {
            var missing = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string dll in dlls)
            {
                try
                {
                    using (ModuleDefinition module = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = _resolver }))
                    {
                        var goneTypes = new HashSet<string>();
                        foreach (TypeReference type in module.GetTypeReferences().Where(IsGames))
                        {
                            if (IsGone(() => type.Resolve()) && goneTypes.Add(type.FullName)) missing.Add(type.FullName);
                        }
                        // A grid of the game's things (Peg[,]) has methods of its own, which aren't the game's.
                        foreach (MemberReference member in module.GetMemberReferences().Where(m => !(m.DeclaringType is ArrayType)))
                        {
                            TypeReference owner = member.DeclaringType?.GetElementType();
                            if (owner == null || !IsGames(owner) || goneTypes.Contains(owner.FullName)) continue;
                            if (IsGone(() => member.Resolve())) missing.Add(owner.FullName + "." + member.Name);
                        }
                    }
                }
                catch (Exception)
                {
                    // Not a .NET DLL (some mods bring native ones) or a damaged one, so there's nothing to check.
                }
            }
            return missing.ToList();
        }

        private bool IsGames(TypeReference type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type.Scope is AssemblyNameReference a && _gameAssemblies.Contains(a.Name);
        }

        /// <summary>Something that can't be looked up because another DLL isn't here counts as present.</summary>
        private static bool IsGone(Func<object> resolve)
        {
            try
            {
                return resolve() == null;
            }
            catch (AssemblyResolutionException)
            {
                return false;
            }
        }

        public void Dispose() => _resolver.Dispose();
    }
}
