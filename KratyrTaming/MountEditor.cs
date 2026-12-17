using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class MountEditor : MonoBehaviour
	{
		private static MountEditor active;
		private GroundMount mount;
		private MountPlacement draft, baseline, basic;
		private MountFit preview;
		private Transform exitMarker;
		private string reference, stamp, feedback = "", boneInput;
		private string[] paths;
		private readonly string[] numbers = new string[3];
		private readonly string[] scalarText = new string[3];
		internal static readonly string[] labels = { "Saddle", "Saddle rotation", "Model scale", "Rider seat", "Rider rotation", "Interaction", "Interaction bounds", "Dismount", "Cargo" };
		private static readonly string[] scalars = { "Exit radius", "Minimum height", "Maximum height" };
		private int group;
		private bool speciesOnly, species, dirty, invalid, admin, inputLocked;
		private float refreshAt;
		private Rect window;
		private CursorLockMode priorLock;
		private bool priorCursor;
		internal static void Open(GroundMount m)
		{
			if (MountLab.Busy) throw new InvalidOperationException("End the fitting lab first.");
			if (m == null || !m.Profile(out _)) throw new InvalidOperationException("Aim at a supported mount.");
			if (m.Occupied) throw new InvalidOperationException("Dismount before adjusting the seat.");
			if (!m.Near(Player.m_localPlayer)) throw new InvalidOperationException("Move within 3 m of the creature.");
			bool sharedOnly=!m.Allowed(Player.m_localPlayer);
			if (sharedOnly && !(m.FitId==MountIdentity.BearSummon && ZNet.instance.LocalPlayerIsAdminOrHost() &&
				!m.Body.IsDead() && MountIdentity.Managed(m.Data)))
				throw new InvalidOperationException("Only the creature's handler can edit its individual placement.");
			Close();
			var editor = new GameObject("KT Mount Placement").AddComponent<MountEditor>();
			active = editor;
			try
			{
				editor.mount = m;
				var bones = new SortedSet<string>(StringComparer.Ordinal);
				foreach (var skin in m.Body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
					foreach (var bone in skin.bones)
					{
						if (!bone || !bone.IsChildOf(m.Body.transform) || bone == m.Body.transform)
							continue;
						var names = new Stack<string>();
						for (var t = bone; t != m.Body.transform; t = t.parent)
							names.Push(t.name);
						bones.Add(string.Join("/", names));
					}
				editor.paths = bones.ToArray();
				editor.admin = ZNet.instance.LocalPlayerIsAdminOrHost();
				editor.speciesOnly=sharedOnly;
				editor.species = sharedOnly || !MountRuntime.Policy.IndividualOverrides;
				if (editor.species && !editor.admin)
					throw new InvalidOperationException("Individual overrides are disabled by the host.");
				editor.window = new Rect(28, 55, 650, 465);
				editor.priorLock = Cursor.lockState;
				editor.priorCursor = Cursor.visible;
				editor.LoadDraft();
				GUIManager.BlockInput(true);
				editor.inputLocked = true;
				Cursor.lockState = CursorLockMode.None;
				Cursor.visible = true;
			}
			catch { Close(); throw; }
		}
		private void LoadDraft()
		{
			mount.Profile(out basic);
			reference = MountDocument.Encode(species ? basic : mount.Effective(basic));
			stamp = species ? MountSettings.Signature(MountDocument.Encode(basic)) : MountSettings.IndividualStamp(mount, basic);
			var shipped = MountDocument.Parse(MountDocument.Defaults());
			baseline = species && shipped.Species.TryGetValue(mount.FitId, out var original) ? original : species && mount.FitId==MountIdentity.BearSummon ? MountIdentity.BearPlacement() : basic;
			SetDraft(MountDocument.Decode(reference));
		}
		private void SetDraft(MountPlacement p)
		{
			draft = p;
			boneInput = p.Bone;
			Fields();
			dirty = true;
		}
		private void Fields()
		{
			for (int i = 0; i < 3; i++)
			{
				numbers[i] = Fmt(draft.Vectors[group][i]);
				scalarText[i] = Fmt(Scalar(i));
			}
			invalid = false;
		}
		private static string Fmt(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
		private float Scalar(int i) => i == 0 ? draft.Clearance : i == 1 ? draft.MinHeight : draft.MaxHeight;
		private void Scalar(int i, float v)
		{
			if (i == 0)
				draft.Clearance = v;
			else if (i == 1)
				draft.MinHeight = v;
			else
				draft.MaxHeight = v;
		}
		private void Update()
		{
			if (!mount.Body || !Player.m_localPlayer || !mount.Near(Player.m_localPlayer) || mount.Occupied || !mount.Profile(out _))
			{
				Close();
				return;
			}
			if (Input.GetKeyDown(KeyCode.Escape))
			{
				Close();
				return;
			}
			if (dirty && Time.unscaledTime >= refreshAt)
			{
				dirty = false;
				refreshAt = Time.unscaledTime + .15f;
				try
				{
					Preview();
					feedback = "";
				}
				catch (Exception e) { preview?.Dispose(); preview = null; feedback = e.GetBaseException().Message; }
			}
		}
		private void Preview()
		{
			draft.Validate();
			if (preview == null || preview.Path != draft.Bone)
			{
				preview?.Dispose();
				preview = null;
				preview = new MountFit(mount.Body, draft, true);
				string seat=mount.Data.GetString(GroundMount.Gear);
				preview.Show(MountEquipment.Fits(seat,draft.Posture)?seat:RidingGear.DefaultSeat(draft.Posture),
					mount.Data.GetString(GroundMount.Bags),RideBridge.ReadItem(mount.Data,GroundMount.Gear)?.m_variant??0);
				MountEquipment.Block(preview.Seat, Vector3.zero, new Vector3(.14f, .25f, .14f), true);
				MountEquipment.Block(preview.Interaction, Vector3.zero, new Vector3(.12f, .12f, .12f), true);
				exitMarker = new GameObject("Exit preview").transform;
				exitMarker.SetParent(preview.Interaction, false);
				MountEquipment.Block(exitMarker, Vector3.zero, new Vector3(.22f, .06f, .22f), true);
			}
			preview.Apply(draft);
			exitMarker.position = preview.ExitOrigin;
			if (!preview.Safe(mount.Body))
				throw new FormatException("Seat, rig or body is outside safe fit limits.");
		}
		private void OnGUI()
		{
			if (active != this)
				return;
			window = GUI.Window(GetInstanceID(), window, Draw, "Mount placement  ·  " + mount.FitId);
		}
		private void Draw(int id)
		{
			bool was = species;
			GUI.enabled = !speciesOnly && MountRuntime.Policy.IndividualOverrides;
			if (GUI.Toggle(new Rect(16, 30, 115, 24), !species, "Individual", "Button"))
				species = false;
			GUI.enabled = admin;
			if (GUI.Toggle(new Rect(136, 30, 115, 24), species, "Species", "Button"))
				species = true;
			GUI.enabled = true;
			if (was != species)
				LoadDraft();
			if (species && mount.FitId==MountIdentity.BearSummon)
				GUI.Label(new Rect(260,30,375,24),"Shared placement for summoned bears only");
			GUI.Label(new Rect(16, 70, 100, 24), "Bone or path");
			string bone = GUI.TextField(new Rect(123, 68, 289, 25), boneInput, 180);
			if (bone != boneInput)
			{
				boneInput = bone;
				draft.Bone = bone;
				dirty = true;
			}
			if (GUI.Button(new Rect(417, 68, 28, 25), new GUIContent("‹", "Previous rig bone")))
				CycleBone(-1);
			if (GUI.Button(new Rect(450, 68, 28, 25), new GUIContent("›", "Next rig bone")))
				CycleBone(1);
			if (GUI.Button(new Rect(485, 68, 145, 25), "Cycle seat pose"))
			{
				draft.Pose = draft.Pose == "attach_chair" ? "native" : "attach_chair";
				dirty = true;
			}
			GUI.Label(new Rect(485, 94, 145, 22), draft.Pose);
			int selected = GUI.SelectionGrid(new Rect(15, 104, 440, 70), group, labels, 3);
			if (selected != group)
			{
				group = selected;
				Fields();
			}
			invalid = false;
			float[] v = draft.Vectors[group];
			for (int i = 0; i < 3; i++)
			{
				int y = 187 + i * 32;
				GUI.Label(new Rect(18, y, 80, 24), "XYZ"[i] + "  " + (group == 1 || group == 4 ? "deg" : group == 2 ? "×" : "m"));
				float slider = GUI.HorizontalSlider(new Rect(83, y + 8, 280, 18), v[i], MountPlacement.Low(group), MountPlacement.High(group));
				if (Mathf.Abs(slider - v[i]) > .0001f)
				{
					v[i] = slider;
					numbers[i] = Fmt(slider);
					dirty = true;
				}
				var input = GUI.TextField(new Rect(377, y, 90, 24), numbers[i], 12);
				Numeric(input, ref numbers[i], MountPlacement.Low(group), MountPlacement.High(group), ref v[i]);
				if (GUI.Button(new Rect(477, y, 68, 24), new GUIContent("Reset", "Restore this axis from the default")))
				{
					v[i] = baseline.Vectors[group][i];
					Fields();
					dirty = true;
				}
			}
			if (GUI.Button(new Rect(552, 187, 80, 56), "Reset\ngroup"))
			{
				Array.Copy(baseline.Vectors[group], v, 3);
				Fields();
				dirty = true;
			}
			for (int i = 0; i < 3; i++)
			{
				int x = 16 + i * 205;
				GUI.Label(new Rect(x, 293, 150, 23), new GUIContent(scalars[i] + " (m)", "Metres measured in the game world"));
				float value = Scalar(i);
				var input = GUI.TextField(new Rect(x, 318, 94, 24), scalarText[i], 12);
				Numeric(input, ref scalarText[i], i == 0 ? .25f : .3f, i == 0 ? .8f : i == 1 ? 10 : 12, ref value);
				Scalar(i, value);
				if (GUI.Button(new Rect(x + 98, 318, 62, 24), "Reset"))
				{
					Scalar(i, i == 0 ? baseline.Clearance : i == 1 ? baseline.MinHeight : baseline.MaxHeight);
					Fields();
					dirty = true;
				}
			}
			GUI.Label(new Rect(16, 349, 610, 28), invalid ? "Enter numbers within the permitted range." : feedback);
			if (GUI.Button(new Rect(16, 385, 95, 28), "Defaults"))
				SetDraft(MountDocument.Decode(MountDocument.Encode(baseline)));
			if (GUI.Button(new Rect(117, 385, 85, 28), "Import"))
				FileAction(false);
			if (GUI.Button(new Rect(208, 385, 85, 28), "Export"))
				FileAction(true);
			GUI.enabled = !invalid;
			if (GUI.Button(new Rect(405, 385, 105, 28), "Save"))
				Save();
			GUI.enabled = true;
			if (GUI.Button(new Rect(520, 385, 110, 28), "Cancel"))
				Close();
			GUI.DragWindow(new Rect(0, 0, 650, 26));
		}
		private void CycleBone(int step)
		{
			if (paths.Length == 0)
				return;
			int i = Array.IndexOf(paths, boneInput);
			boneInput = paths[(i + step + paths.Length) % paths.Length];
			draft.Bone = boneInput;
			dirty = true;
		}
		private void Numeric(string input, ref string text, float lo, float hi, ref float value)
		{
			bool changed = text != input;
			text = input;
			if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !(number >= lo && number <= hi))
			{
				invalid = true;
				return;
			}
			if (changed)
			{
				value = number;
				dirty = true;
			}
		}
		private void FileAction(bool export)
		{
			try
			{
				string file = Path.Combine(Plugin.DirectoryPath, "Placement-" + mount.FitId + ".yaml");
				if (export)
				{
					draft.Validate();
					Plugin.WriteFile(file, MountDocument.Encode(draft));
				}
				else
				{
					if (new FileInfo(file).Length > 8192)
						throw new FormatException("Placement file too large.");
					SetDraft(MountDocument.Decode(File.ReadAllText(file)));
				}
				feedback = Path.GetFileName(file);
			}
			catch (Exception e) { feedback = e.GetBaseException().Message; }
		}
		private void Save()
		{
			try
			{
				Preview();
				string raw = MountDocument.Encode(draft);
				if (species)
					MountSettings.SaveSpecies(mount.FitId, stamp, raw);
				else
					mount.View.InvokeRPC("KT_SetFit1", stamp, raw == MountDocument.Encode(basic) ? "" : raw);
				Close();
			}
			catch (Exception e) { feedback = e.GetBaseException().Message; }
		}
		internal static void Close()
		{
			if (!active)
				return;
			var editor = active;
			active = null;
			editor.preview?.Dispose();
			if (editor.inputLocked)
			{
				GUIManager.BlockInput(false);
				Cursor.lockState = editor.priorLock;
				Cursor.visible = editor.priorCursor;
			}
			Destroy(editor.gameObject);
		}
	}
}
