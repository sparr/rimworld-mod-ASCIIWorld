using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace ASCIIWorld
{
	// Registers one class's Harmony patches, naming the patch methods by name on that class. A
	// target that cannot be found (a game update renamed it) or a patch Harmony rejects is
	// logged as a warning and skipped, and every other patch still applies: each covers one
	// part of the drawing or the interface, which then stays vanilla. Failures lists them, and
	// the in-game startup test fails on any.
	public readonly struct Patcher
	{
		public static readonly List<string> Failures = new List<string>();

		public readonly Harmony Harmony;
		private readonly Type owner;

		public Patcher(Harmony harmony, Type owner)
		{
			Harmony = harmony;
			this.owner = owner;
		}

		public bool Patch(Type type, string name, string prefix = null, string postfix = null, string transpiler = null, string finalizer = null) =>
			Apply(AccessTools.Method(type, name), $"{type.Name}.{name}", prefix, postfix, transpiler, finalizer);

		public bool Patch(Type type, string name, Type[] args, string prefix = null, string postfix = null, string transpiler = null, string finalizer = null) =>
			Apply(AccessTools.Method(type, name, args), $"{type.Name}.{name}", prefix, postfix, transpiler, finalizer);

		public bool Getter(Type type, string name, string prefix = null, string postfix = null, string transpiler = null, string finalizer = null) =>
			Apply(AccessTools.PropertyGetter(type, name), $"{type.Name}.{name}", prefix, postfix, transpiler, finalizer);

		public bool Patch(MethodBase target, string prefix = null, string postfix = null, string transpiler = null, string finalizer = null) =>
			Apply(target, target == null ? "a method" : $"{target.DeclaringType?.Name}.{target.Name}", prefix, postfix, transpiler, finalizer);

		private bool Apply(MethodBase target, string what, string prefix, string postfix, string transpiler, string finalizer)
		{
			if (target == null)
			{
				Fail($"{what} (for {owner.Name})", "not found");
				return false;
			}
			try
			{
				Harmony.Patch(target, Method(prefix), Method(postfix), Method(transpiler), Method(finalizer));
				return true;
			}
			catch (Exception e)
			{
				Fail($"{what} (for {owner.Name})", e.Message);
				return false;
			}
		}

		private HarmonyMethod Method(string name)
		{
			if (name == null)
				return null;
			MethodInfo m = AccessTools.Method(owner, name);
			if (m == null)
				throw new MissingMethodException(owner.Name, name);
			return new HarmonyMethod(m);
		}

		// A transpiler's body: calls to each from go to its to instead, a static method taking the
		// same arguments (with the instance first, for an instance method).
		public static IEnumerable<CodeInstruction> Reroute(IEnumerable<CodeInstruction> instructions, params (MethodInfo from, MethodInfo to)[] map)
		{
			foreach (CodeInstruction i in instructions)
			{
				foreach ((MethodInfo from, MethodInfo to) in map)
				{
					if (from != null && i.Calls(from))
					{
						i.opcode = OpCodes.Call;
						i.operand = to;
						break;
					}
				}
				yield return i;
			}
		}

		public static void Fail(string what, string why)
		{
			Failures.Add(what);
			Log.Warning($"[ASCIIWorld] not patched: {what}: {why}");
		}
	}
}
