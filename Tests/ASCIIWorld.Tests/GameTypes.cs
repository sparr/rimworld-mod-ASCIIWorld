using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ASCIIWorld.Tests;

// Class ancestry read from the game's Assembly-CSharp.dll without loading it: each type in
// Verse, Verse.AI, RimWorld, and RimWorld.Planet with its base types, nearest first, by
// short name. Base types in other assemblies are followed into the assemblies beside it
// (the UnityEngine modules or stubs, and the runtime's), through type forwarders, and the
// chain stops at a type none of them defines.
public static class GameTypes
{
	private static readonly HashSet<string> Namespaces = new() { "Verse", "Verse.AI", "RimWorld", "RimWorld.Planet" };

	public static IEnumerable<(string name, List<string> ancestry)> Ancestry(string assemblyPath)
	{
		using var assemblies = new AssemblySet(Path.GetDirectoryName(assemblyPath));
		MetadataReader md = assemblies.Open(Path.GetFileNameWithoutExtension(assemblyPath));
		var result = new List<(string, List<string>)>();
		foreach (TypeDefinitionHandle h in md.TypeDefinitions)
		{
			TypeDefinition t = md.GetTypeDefinition(h);
			if (t.GetDeclaringType().IsNil == false || !Namespaces.Contains(md.GetString(t.Namespace)))
				continue;
			var list = new List<string> { md.GetString(t.Name) };
			EntityHandle b = t.BaseType;
			MetadataReader r = md;
			for (int depth = 0; !b.IsNil && depth < 64; depth++)
			{
				(r, b, string name) = assemblies.Base(r, b);
				if (name == null)
					break;
				list.Add(name);
			}
			result.Add((list[0], list));
		}
		return result;
	}

	private sealed class AssemblySet : IDisposable
	{
		private readonly string dir;
		private readonly Dictionary<string, (PEReader pe, MetadataReader md)> open = new(StringComparer.OrdinalIgnoreCase);

		public AssemblySet(string dir) => this.dir = dir;

		public MetadataReader Open(string name)
		{
			if (open.TryGetValue(name, out var o))
				return o.md;
			string path = Path.Combine(dir, name + ".dll");
			if (!File.Exists(path))
			{
				open[name] = (null, null);
				return null;
			}
			var pe = new PEReader(File.OpenRead(path));
			MetadataReader md = pe.HasMetadata ? pe.GetMetadataReader() : null;
			open[name] = (pe, md);
			return md;
		}

		// The short name of the type a base type handle names, and that type's own base,
		// with the reader it belongs to; a null name when it cannot be found.
		public (MetadataReader, EntityHandle, string) Base(MetadataReader r, EntityHandle h)
		{
			switch (h.Kind)
			{
			case HandleKind.TypeDefinition:
			{
				TypeDefinition t = r.GetTypeDefinition((TypeDefinitionHandle)h);
				return (r, t.BaseType, r.GetString(t.Name));
			}
			case HandleKind.TypeSpecification:
			{
				// A generic instantiation: GENERICINST (CLASS | VALUETYPE) TypeDefOrRef ...
				BlobReader blob = r.GetBlobReader(r.GetTypeSpecification((TypeSpecificationHandle)h).Signature);
				if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
					return (r, default, null);
				blob.ReadSignatureTypeCode();
				return Base(r, blob.ReadTypeHandle());
			}
			case HandleKind.TypeReference:
			{
				TypeReference tr = r.GetTypeReference((TypeReferenceHandle)h);
				string ns = r.GetString(tr.Namespace), name = r.GetString(tr.Name);
				if (tr.ResolutionScope.Kind != HandleKind.AssemblyReference)
					return (r, default, name);
				string asm = r.GetString(r.GetAssemblyReference((AssemblyReferenceHandle)tr.ResolutionScope).Name);
				(MetadataReader target, TypeDefinitionHandle def) = Find(asm, ns, name, 0);
				if (target == null)
					return (r, default, name);
				return (target, target.GetTypeDefinition(def).BaseType, name);
			}
			default:
				return (r, default, null);
			}
		}

		private (MetadataReader, TypeDefinitionHandle) Find(string asm, string ns, string name, int depth)
		{
			MetadataReader md = Open(asm);
			if (md == null || depth > 8)
				return (null, default);
			foreach (TypeDefinitionHandle h in md.TypeDefinitions)
			{
				TypeDefinition t = md.GetTypeDefinition(h);
				if (t.GetDeclaringType().IsNil && md.StringComparer.Equals(t.Name, name) && md.StringComparer.Equals(t.Namespace, ns))
					return (md, h);
			}
			foreach (ExportedTypeHandle h in md.ExportedTypes)
			{
				ExportedType e = md.GetExportedType(h);
				if (e.IsForwarder && md.StringComparer.Equals(e.Name, name) && md.StringComparer.Equals(e.Namespace, ns)
					&& e.Implementation.Kind == HandleKind.AssemblyReference)
					return Find(md.GetString(md.GetAssemblyReference((AssemblyReferenceHandle)e.Implementation).Name), ns, name, depth + 1);
			}
			return (null, default);
		}

		public void Dispose()
		{
			foreach ((PEReader pe, _) in open.Values)
				pe?.Dispose();
		}
	}
}
