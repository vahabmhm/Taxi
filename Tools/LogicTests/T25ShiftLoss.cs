using System; using System.Linq; using UnityEngine; using UnityEngine.UI; using EndlessCarChase; using EndlessCarChase.Modes;
// Tests for the endless shift's loss rules ( TaxiShiftLoss ) and the loss reason card on the shift's result screen
public static partial class T {
  static void TestShiftLossLicense(){
    var loss = new TaxiShiftLoss(new TaxiShiftLossRules());
    Check(loss.LicensePoints==0 && !loss.LicenseInDanger, "license: a new shift starts with no penalty points");
    Check(TaxiShiftLoss.PointsFor(TaxiViolation.RedLight)==3 && TaxiShiftLoss.PointsFor(TaxiViolation.WreckPolice)==6 && TaxiShiftLoss.PointsFor(TaxiViolation.Speeding)==1, "license: points per violation");
    Check(loss.AddViolation(TaxiViolation.RedLight)==TaxiShiftEnd.None && loss.AddViolation(TaxiViolation.TrafficCrash)==TaxiShiftEnd.None, "license: 6 points don't end the shift");
    Check(loss.AddViolation(TaxiViolation.RamPolice)==TaxiShiftEnd.None && loss.LicensePoints==10 && loss.LicenseInDanger, "license: 10 points warn");
    loss.Tick(24); Check(loss.LicensePoints==10, "license: no point taken before the clean time");
    loss.Tick(1.5f); Check(loss.LicensePoints==9, "license: 25 clean seconds take one point away");
    Check(loss.AddViolation(TaxiViolation.RedLight)==TaxiShiftEnd.License && loss.LicensePoints==12, "license: 12 points end the shift");
    Check(loss.WorstViolation==TaxiViolation.RamPolice && loss.Describe(TaxiShiftEnd.License,0,0).Contains("حمله به ماشین پلیس"), "license: the card names the worst violation");
    loss.Forgive(TaxiShiftEnd.License,0,0); Check(loss.LicensePoints==6, "license: the second chance gives back half");
  }

  static void TestShiftLossFired(){
    var loss = new TaxiShiftLoss(new TaxiShiftLossRules());
    Check(loss.AddRating(1)==TaxiShiftEnd.None && loss.AddRating(1)==TaxiShiftEnd.None && loss.AddRating(2)==TaxiShiftEnd.None, "fired: not judged before 4 rides");
    Check(loss.RatingInDanger, "fired: warned when one more bad ride could end it");
    Check(loss.AddRating(2)==TaxiShiftEnd.Fired, "fired: 4 rides averaging 1.5 end the shift");
    var good = new TaxiShiftLoss(new TaxiShiftLossRules());
    for (int i=0;i<5;i++) good.AddRating(5);
    Check(good.AddRating(1)==TaxiShiftEnd.None && good.AddRating(1)==TaxiShiftEnd.None && good.RecentRides==5, "fired: only the last 5 rides count, good rides protect");
    Check(Mathf.Abs(good.RecentAverage-3.4f)<0.01f, "fired: recent average of the window");
    loss.Forgive(TaxiShiftEnd.Fired,0,0); Check(loss.RecentRides==0 && loss.AddRating(1)==TaxiShiftEnd.None, "fired: the second chance clears the ratings");
    Check(new TaxiShiftLoss(null).Describe(TaxiShiftEnd.Fired,0,0).Contains("ستاره"), "fired: the card text");
  }

  static void TestShiftLossDebtStrikesArrest(){
    var loss = new TaxiShiftLoss(new TaxiShiftLossRules());
    Check(loss.Debt(80,100)==0 && loss.CheckDebt(80,100)==TaxiShiftEnd.None, "bankrupt: fines under the fares are no debt");
    Check(loss.Debt(190,100)==90 && loss.CheckDebt(190,100)==TaxiShiftEnd.None, "bankrupt: 90 coins of debt not yet");
    Check(loss.CheckDebt(200,100)==TaxiShiftEnd.Bankrupt, "bankrupt: 100 coins of debt end the shift");
    loss.Forgive(TaxiShiftEnd.Bankrupt,200,100); Check(loss.Debt(200,100)==0 && loss.Debt(250,100)==50, "bankrupt: the second chance forgives the debt so far, not new fines");
    Check(loss.Describe(TaxiShiftEnd.Bankrupt,200,100).Contains("۲۰۰") && loss.Describe(TaxiShiftEnd.Bankrupt,200,100).Contains("۱۰۰"), "bankrupt: the card shows the fines and the fares");
    Check(loss.AddStrike("a")==TaxiShiftEnd.None && loss.AddStrike("b")==TaxiShiftEnd.None && loss.Strikes==2, "strikes: two let-down passengers don't end the shift");
    Check(loss.AddStrike("مسافر عجول دیر رسید")==TaxiShiftEnd.Strikes && loss.Describe(TaxiShiftEnd.Strikes,0,0).Contains("مسافر عجول دیر رسید"), "strikes: the third ends it and the card names it");
    loss.Forgive(TaxiShiftEnd.Strikes,0,0); Check(loss.Strikes==0, "strikes: the second chance clears them");
    Check(loss.CheckArrest(2)==TaxiShiftEnd.None, "arrest: caught at 2 stars is only a fine");
    Check(loss.CheckArrest(4)==TaxiShiftEnd.Arrested && loss.Describe(TaxiShiftEnd.Arrested,0,0).Contains("۴"), "arrest: caught at 4 stars ends the shift");
  }

  static void TestShiftLossTexts(){
    var loss = new TaxiShiftLoss(new TaxiShiftLossRules());
    foreach (TaxiShiftEnd reason in Enum.GetValues(typeof(TaxiShiftEnd))) {
      if (reason==TaxiShiftEnd.None) continue;
      bool latin = (TaxiShiftLoss.GetTitle(reason)+loss.Describe(reason,10,5)+TaxiShiftLoss.GetTip(reason)+loss.SecondChanceLabel(reason)).Any(c=>c<128 && char.IsLetter(c));
      Check(!latin && TaxiShiftLoss.GetTip(reason).Length>10, "texts: "+reason+" has Persian title, detail, tip and video label");
    }
    Check(TaxiShiftLoss.GetIcon(TaxiShiftEnd.Bankrupt)==null && TaxiShiftLoss.GetIcon(TaxiShiftEnd.Arrested)=="Icons/lock", "texts: icons ( the dollar coin for bankrupt )");
    Check(loss.SecondChanceLabel(TaxiShiftEnd.TimeUp).Contains("۳۰"), "texts: time up second chance adds 30 seconds");
  }

  static void TestShiftLossFlow(){
    PlayerPrefs.SetInt("SelectedGameMode", 0);
    var go = new GameObject("GameController"); var gc = go.AddComponent<ECCGameController>();
    var mode = ECCGameModeManager.AttachMode(gc) as ECCEndlessMode; gc.activeMode = mode;
    Check(mode!=null && mode.Loss!=null && mode.EndReason==TaxiShiftEnd.None, "flow: the shift has its loss rules");
    var end = typeof(ECCEndlessMode).GetMethod("EndShift", System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
    end.Invoke(mode, new object[]{ TaxiShiftEnd.Arrested });
    Check(ECCContinueOfferUI.IsOpen && Time.timeScale==0 && mode.EndReason==TaxiShiftEnd.None, "flow: first loss offers the second chance, game frozen");
    var offer = UnityEngine.Object.FindAllRoots().LastOrDefault(r=>r.gameObject.name=="CanvasContinueOffer");
    Check(offer!=null && Texts(offer).Contains(ECCPersianText.Fix("دستگیر شدی!")) && Texts(offer).Contains(ECCPersianText.Fix("تماشای ویدئو و آزادی با وثیقه")), "flow: the offer names the reason and its video");
    FindAll<Button>(offer,"ButtonDecline")[0].onClick.Invoke();
    Check(!ECCContinueOfferUI.IsOpen && Time.timeScale==1 && mode.EndReason==TaxiShiftEnd.Arrested, "flow: declining ends the shift with the reason");
    var go2 = new GameObject("GameController2"); var gc2 = go2.AddComponent<ECCGameController>();
    var mode2 = ECCGameModeManager.AttachMode(gc2) as ECCEndlessMode; gc2.activeMode = mode2;
    typeof(ECCEndlessMode).GetField("secondChanceUsed", System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(mode2, true);
    end.Invoke(mode2, new object[]{ TaxiShiftEnd.Bankrupt });
    Check(!ECCContinueOfferUI.IsOpen && mode2.EndReason==TaxiShiftEnd.Bankrupt, "flow: no second offer after the second chance was used");
    var go3 = new GameObject("GameController3"); var gc3 = go3.AddComponent<ECCGameController>();
    var mode3 = ECCGameModeManager.AttachMode(gc3) as ECCEndlessMode; gc3.activeMode = mode3;
    end.Invoke(mode3, new object[]{ TaxiShiftEnd.Wrecked });
    Check(!ECCContinueOfferUI.IsOpen && mode3.EndReason==TaxiShiftEnd.Wrecked, "flow: a wreck has its own revive offer, not this one");
  }

  static void TestShiftLossCard(){
    ECCEndlessResultUI.Show(null, 120, 300, false, 2, TaxiShiftEnd.License, "۱۲ نمره‌ی منفی گرفتی.");
    Check(ECCEndlessResultUI.IsOpen, "card: the shift result screen opens with a reason");
    var root = UnityEngine.Object.FindAllRoots().LastOrDefault(r=>r.gameObject.name=="CanvasEndlessResult");
    string texts = root==null ? string.Empty : Texts(root);
    Check(texts.Contains(ECCPersianText.Fix("دلیل پایان شیفت")), "card: the reason caption");
    Check(texts.Contains(ECCPersianText.Fix("گواهینامه‌ات ضبط شد!")), "card: the reason title");
    Check(texts.Contains(ECCPersianText.Fix("۱۲ نمره‌ی منفی گرفتی.")), "card: what happened");
    Check(texts.Contains(ECCPersianText.Fix("نکته: " + TaxiShiftLoss.GetTip(TaxiShiftEnd.License))), "card: the tip");
    Check(root!=null && FindAll<Image>(root,"Reason").Count==1 && FindAll<Image>(root,"Glyph").Count>=1, "card: the colored reason card with its icon");
  }
}
