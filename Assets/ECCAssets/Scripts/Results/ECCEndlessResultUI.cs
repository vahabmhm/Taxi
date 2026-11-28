using UnityEngine;
using UnityEngine.UI;

namespace EndlessCarChase
{
    /// <summary>
    /// The end of an endless chase, on the shared result card ( ECCResultCard ): a crown badge ( with light rays and
    /// confetti for a new record ), the wanted level reached as stars, the money earned ( already added to the wallet ),
    /// the record ( or how much was missing to beat it ), a pulsing «دوباره» and «منو».
    /// The continue offer ( video or coins ) already happened when the car was wrecked
    /// </summary>
    public class ECCEndlessResultUI : MonoBehaviour
    {
        static ECCEndlessResultUI open;

        ECCGameController gameController;
        bool leaving = false;

        public static bool IsOpen
        {
            get { return open != null; }
        }

        public static void Show(ECCGameController gameController, int score, int highScore, bool newRecord, int wantedLevel)
        {
            Show(gameController, score, highScore, newRecord, wantedLevel, TaxiShiftEnd.None, string.Empty);
        }

        /// <summary>
        /// The end of the shift, with a colored card that tells why it ended ( reason: the loss rule, detail: what
        /// happened with this shift's numbers ) and a tip for the next shift
        /// </summary>
        public static void Show(ECCGameController gameController, int score, int highScore, bool newRecord, int wantedLevel, TaxiShiftEnd reason, string detail)
        {
            if (open) return;

            ECCResultCard card = ECCResultCard.Create("CanvasEndlessResult", 80, "شیفت بی‌نهایت", ECCCarTheme.CandyOrange);

            ECCEndlessResultUI ui = card.Panel.gameObject.AddComponent<ECCEndlessResultUI>();
            ui.gameController = gameController;
            open = ui;

            bool hasReason = reason != TaxiShiftEnd.None;

            if (newRecord || hasReason == false)
            {
                card.Badge("Icons/crown", newRecord ? ECCCarTheme.Hex(0xFFB020) : ECCCarTheme.Hex(0x8E5CF7), newRecord);
                card.Title(newRecord ? "رکورد جدید!" : "پایان شیفت!", newRecord ? ECCCarTheme.CandyGreenShade : ECCCarTheme.CandyRed, 46);
            }
            else
            {
                Image badge = card.Badge(TaxiShiftLoss.GetIcon(reason), TaxiShiftLoss.GetColor(reason), false);

                if (TaxiShiftLoss.GetIcon(reason) == null) AddDollar(badge.transform, 74);

                card.Title("پایان شیفت!", ECCCarTheme.CandyRed, 44);
            }

            if (hasReason) ReasonCard(card, reason, detail);

            // Taxi: the passengers' average rating, the passengers and the fines of the shift
            TaxiSession session = TaxiSession.Instance;
            TaxiPolice police = TaxiPolice.Instance;

            int delivered = session ? session.PlayerDeliveries : 0;
            int rating = session ? Mathf.RoundToInt(session.AverageRating) : 0;

            card.Stars(5, rating, 46);
            card.Line("مسافر: " + ECCUIKit.PersianDigits(delivered) + " · توقف عالی: " + ECCUIKit.PersianDigits(session ? session.PerfectStops : 0), 22, 32);

            // The driver's rank, kept across the shifts
            if (TaxiDriverRank.Rides > 0) card.Line("رتبه: " + TaxiDriverRank.CurrentRank.title + " · امتیاز راننده " + TaxiDriverRank.FormatRating(TaxiDriverRank.Rating), 20, 30, ECCCarTheme.CandyOrangeShade);

            if (police && police.TotalFined > 0) card.Line("جریمه‌ی پلیس: " + ECCUIKit.PersianDigits(police.TotalFined) + " سکه", 20, 30, ECCCarTheme.CandyRed);

            card.MoneyPill("درآمد این شیفت", score);

            if (newRecord) card.InfoBox("Icons/trophy", ECCCarTheme.Hex(0xFFB020), "رکورد تازه‌ی تو: " + ECCUIKit.PersianDigits(highScore) + " سکه", 66);
            else card.InfoBox("Icons/trophy", ECCCarTheme.CandyBlue, "رکورد: " + ECCUIKit.PersianDigits(highScore) + " سکه · " + ECCUIKit.PersianDigits(Mathf.Max(0, highScore - score + 1)) + " سکه تا رکورد جدید", 66);

            card.Space(4);

            Button retry = card.WideButton("ButtonRetry", "دوباره", ECCCarTheme.CandyOrange, "Icons/play", 92, 34);
            retry.onClick.AddListener(delegate { ui.Leave(true); });
            ECCPulse.Set(retry, true, 0.04f);

            card.ButtonRow(72, new ECCResultCard.ButtonSpec("ButtonMenu", "منو", ECCCarTheme.CandyGray, "Icons/home", delegate { ui.Leave(false); }));

            card.Finish();

            if (newRecord) ECCRewardFx.Confetti();

            if (score > 0) ECCRewardFx.ShowCoins(score);
        }

        static void AddDollar(Transform parent, float size)
        {
            Image dollar = ECCRuntimeUI.CreateImage("Dollar", parent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size), Color.white);
            dollar.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            dollar.sprite = ECCCoinBalanceButton.DollarSprite;
            dollar.preserveAspect = true;
            dollar.raycastTarget = false;
        }

        /// <summary>
        /// «دلیل پایان شیفت»: a card in the reason's color with its icon in a white disc, the reason as a title, what
        /// happened, and a light strip with a tip. Pops in after the badge
        /// </summary>
        static void ReasonCard(ECCResultCard card, TaxiShiftEnd reason, string detail)
        {
            const float Height = 196;

            Color color = TaxiShiftLoss.GetColor(reason);
            Color shade = new Color(color.r * 0.7f, color.g * 0.7f, color.b * 0.7f, 1);
            float width = card.ContentWidth;
            Vector2 center = new Vector2(0.5f, 0.5f);

            RectTransform row = card.CustomRow(Height);

            // A darker edge under the card, like the candy buttons
            Image under = ECCCarTheme.CreatePanel("Shade", row, center, new Vector2(0, -6), new Vector2(width, Height - 6), shade);
            under.pixelsPerUnitMultiplier = 2;
            under.raycastTarget = false;

            Image face = ECCCarTheme.CreatePanel("Reason", row, center, Vector2.zero, new Vector2(width, Height - 6), color);
            face.pixelsPerUnitMultiplier = 2;
            face.raycastTarget = false;
            face.gameObject.AddComponent<ECCDelayedPop>().delay = 0.35f;

            // The icon on the right ( reading order ), in a white disc
            Image disc = ECCUIKit.CreateCircle("Disc", face.transform, new Vector2(1, 1), new Vector2(-18, -16), 78, Color.white);
            disc.rectTransform.pivot = new Vector2(1, 1);
            disc.raycastTarget = false;

            string icon = TaxiShiftLoss.GetIcon(reason);

            if (icon != null)
            {
                Image glyph = ECCCarTheme.CreateIcon("Glyph", disc.transform, icon, center, Vector2.zero, 46, color);
                glyph.rectTransform.pivot = center;
            }
            else AddDollar(disc.transform, 62);

            Text caption = ECCRuntimeUI.CreateText("Caption", face.transform, "دلیل پایان شیفت", 18, new Vector2(1, 1), new Vector2(-112, -14), new Vector2(width - 140, 26), new Color(1, 1, 1, 0.8f));
            caption.rectTransform.pivot = new Vector2(1, 1);
            caption.alignment = TextAnchor.MiddleRight;

            Text title = ECCRuntimeUI.CreateText("Title", face.transform, TaxiShiftLoss.GetTitle(reason), 32, new Vector2(1, 1), new Vector2(-112, -40), new Vector2(width - 140, 44), Color.white);
            title.rectTransform.pivot = new Vector2(1, 1);
            title.alignment = TextAnchor.MiddleRight;
            title.font = ECCCarTheme.TitleFont;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 18;
            title.resizeTextMaxSize = 32;
            ECCCarTheme.CandyLabel(title);

            Text what = ECCRuntimeUI.CreateText("Detail", face.transform, detail, 20, new Vector2(1, 1), new Vector2(-22, -96), new Vector2(width - 44, 46), Color.white);
            what.rectTransform.pivot = new Vector2(1, 1);
            what.alignment = TextAnchor.MiddleRight;
            what.horizontalOverflow = HorizontalWrapMode.Wrap;
            what.resizeTextForBestFit = true;
            what.resizeTextMinSize = 13;
            what.resizeTextMaxSize = 20;

            // The tip, on a light strip at the bottom
            Image strip = ECCCarTheme.CreatePanel("Tip", face.transform, new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(width - 24, 44), new Color(1, 1, 1, 0.9f));
            strip.rectTransform.pivot = new Vector2(0.5f, 0);
            strip.pixelsPerUnitMultiplier = 3;
            strip.raycastTarget = false;

            Image bulb = ECCCarTheme.CreateIcon("Bulb", strip.transform, "Icons/bolt", new Vector2(1, 0.5f), new Vector2(-10, 0), 28, shade);
            bulb.rectTransform.pivot = new Vector2(1, 0.5f);

            Text tip = ECCRuntimeUI.CreateText("Text", strip.transform, "نکته: " + TaxiShiftLoss.GetTip(reason), 17, new Vector2(1, 0.5f), new Vector2(-44, 0), new Vector2(width - 80, 40), ECCCarTheme.CardInk);
            tip.rectTransform.pivot = new Vector2(1, 0.5f);
            tip.alignment = TextAnchor.MiddleRight;
            tip.horizontalOverflow = HorizontalWrapMode.Wrap;
            tip.resizeTextForBestFit = true;
            tip.resizeTextMinSize = 12;
            tip.resizeTextMaxSize = 17;
            ECCCarTheme.InkText(tip, ECCCarTheme.CardInk);
        }

        void Leave(bool retry)
        {
            if (leaving) return;

            leaving = true;

            ECCGameController controller = gameController;

            if (open == this) open = null;

            ECCUIKit.ClosePopup(this);

            if (controller) controller.ReloadScene(retry);
        }

        void OnDestroy()
        {
            if (open == this) open = null;
        }
    }
}
