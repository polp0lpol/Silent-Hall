using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SilentHall.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class EvidenceNewGameMenu : MonoBehaviour
    {
        [SerializeField] MainMenuController menu;
        [SerializeField] Button playButton;
        [SerializeField] Font font;

        GameObject m_Main;
        GameObject m_Confirmation;
        Text m_Question;
        const string Question = "Начать новое расследование? Дневник откроется пустым.";

        void Start()
        {
            if (playButton == null || menu == null)
                return;

            var playRect = (RectTransform)playButton.transform;
            Transform mainPanel = playRect.parent;
            m_Main = mainPanel.gameObject;
            var newGame = Instantiate(playButton, mainPanel);
            newGame.name = "New Game";
            newGame.onClick = new Button.ButtonClickedEvent();
            newGame.onClick.AddListener(() => SetConfirmation(true));
            newGame.GetComponentInChildren<TMP_Text>().text = "Новая игра";
            playButton.GetComponentInChildren<TMP_Text>().text = "Продолжить";
            playRect.anchoredPosition += Vector2.up * 60f;

            var background = EvidenceUI.Rect(mainPanel.parent, "Confirm new game", Vector2.zero, Vector2.one);
            m_Confirmation = background.gameObject;
            EvidenceUI.Panel(background, new Color(0.06f, 0.045f, 0.04f, 0.9f), true);
            var center = Vector2.one * 0.5f;
            var panel = EvidenceUI.Rect(background, "Dialog", center, center, -276, -112, -276, -112);
            EvidenceUI.Panel(panel, new Color32(38, 31, 26, 255));
            m_Question = EvidenceUI.Label(EvidenceUI.Rect(panel, "Question", new Vector2(0f, 0.34f), Vector2.one,
                24, 4, 24, 12), font, Question, 23, new Color32(235, 222, 194, 255), TextAnchor.MiddleCenter);
            AddButton(panel, "Начать", new Vector2(0.06f, 0.07f), new Vector2(0.48f, 0.31f), StartNewGame);
            AddButton(panel, "Отмена", new Vector2(0.52f, 0.07f), new Vector2(0.94f, 0.31f), () => SetConfirmation(false));
            m_Confirmation.SetActive(false);
        }

        void Update()
        {
            if (m_Confirmation != null && m_Confirmation.activeSelf && Input.GetKeyDown(KeyCode.Escape))
                SetConfirmation(false);
        }

        void AddButton(Transform parent, string title, Vector2 min, Vector2 max, UnityEngine.Events.UnityAction action)
        {
            var rect = EvidenceUI.Rect(parent, title, min, max);
            EvidenceUI.Button(EvidenceUI.Panel(rect, new Color32(120, 97, 72, 255), true)).onClick.AddListener(action);
            EvidenceUI.Label(EvidenceUI.Rect(rect, "Caption", Vector2.zero, Vector2.one), font,
                title, 20, new Color32(243, 230, 198, 255), TextAnchor.MiddleCenter);
        }

        void SetConfirmation(bool visible)
        {
            m_Main.SetActive(!visible);
            m_Question.text = Question;
            m_Confirmation.SetActive(visible);
        }

        void StartNewGame()
        {
            if (new EvidenceSaveSystem().StartNewGame())
                menu.PlayGame();
            else
                m_Question.text = "Не удалось создать новое расследование. Текущий дневник сохранён.";
        }
    }
}
