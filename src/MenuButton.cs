using System.Linq;
using PeglinUI.MainMenu;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PeglinModHub
{
    /// <summary>The Mods entry in the main menu's column of buttons, made from the game's own Options entry.</summary>
    internal static class MenuButton
    {
        private const string ButtonName = "PeglinModHub_Mods";

        internal static void Add()
        {
            PlayButton play = Object.FindObjectsOfType<PlayButton>().FirstOrDefault(p => p.continueButton != null);
            Transform column = play != null ? play.transform.parent : null;
            if (column == null || column.Find(ButtonName) != null) return;

            var entries = column.Cast<Transform>().Select(t => t.GetComponent<Button>()).Where(b => b != null).ToList();
            Button options = entries.FirstOrDefault(b => b.name.ToLowerInvariant().Contains("option") || b.name.ToLowerInvariant().Contains("setting"));
            Button source = options != null ? options : play.continueButton;

            // Copied under an inactive parent, so none of the copy's scripts wake up before it's been adjusted.
            var holder = new GameObject("PeglinModHub_Holder");
            holder.SetActive(false);
            GameObject copy = Object.Instantiate(source.gameObject, holder.transform, false);
            copy.name = ButtonName;
            foreach (MonoBehaviour script in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                string type = script != null ? script.GetType().Name : "";
                if (type == "Localize" || type == "DOTweenSinWaveText" || type == "RewiredUIButtonTrigger") Object.DestroyImmediate(script);
            }
            foreach (Transform prompt in copy.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("ControllerButton")).ToArray())
            {
                if (prompt != null) Object.DestroyImmediate(prompt.gameObject);
            }
            foreach (TMP_Text text in copy.GetComponentsInChildren<TMP_Text>(true)) text.text = "Mods";
            Button button = copy.GetComponent<Button>();
            // A new event drops the original's own click actions, including ones set up in the editor.
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => ModsScreen.Open(copy));

            copy.transform.SetParent(column, false);
            copy.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
            copy.AddComponent<UpdateNotice>();
            copy.SetActive(true);
            Object.Destroy(holder);

            bool laidOut = column.GetComponent<LayoutGroup>() != null;
            Plugin.Log.LogInfo($"Mods button added after {source.name}. Menu: {string.Join(", ", entries.Select(b => b.name))}; layout group: {laidOut}.");
            if (Plugin.Mods.HasNews) ModsScreen.Open(copy);
        }
    }
}
