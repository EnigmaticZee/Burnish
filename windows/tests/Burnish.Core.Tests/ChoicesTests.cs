using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    [TestClass]
    public class ChoicesTests
    {
        static readonly DateTime Noon = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

        static InstalledApp App(string name = "Sample", string publisher = "Maker", string code = "{1}") =>
            new InstalledApp { Name = name, Publisher = publisher, ListedVersion = "1.0", ProductCode = code };

        static CheckResult Update(string version, InstalledApp app = null) =>
            new CheckResult { App = app ?? App(), Status = Status.UpdateAvailable, NewVersion = version };

        [TestMethod]
        public void ASkippedVersionStaysQuietUntilSomethingNewer()
        {
            var choices = new Choices();
            Assert.AreEqual(Place.Update, choices.PlaceOf(Update("1.1")));
            choices.Skip(Update("1.1"));
            Assert.AreEqual(Place.Skipped, choices.PlaceOf(Update("1.1")));
            Assert.AreEqual(Place.Skipped, choices.PlaceOf(Update("1.0.9")), "the catalogue went back a version");
            Assert.AreEqual(Place.Update, choices.PlaceOf(Update("1.2")));
        }

        [TestMethod]
        public void UpdateAllLeavesWhatThePersonHasToChoose()
        {
            var choices = new Choices();
            Assert.IsTrue(choices.IsInUpdateAll(Update("1.1")));
            var major = Update("2.0"); major.IsMajorUpgrade = true;
            Assert.IsFalse(choices.IsInUpdateAll(major), "it may cost money");
            var tool = Update("1.1"); tool.IsTool = true;
            Assert.IsFalse(choices.IsInUpdateAll(tool), "the app doesn't list it either");
            var itself = Update("1.1"); itself.UsesOffer = true; itself.Offer = new Offer { Kind = OfferKind.UpdatesItself };
            Assert.IsFalse(choices.IsInUpdateAll(itself), "Burnish can't install it");
            choices.Skip(Update("1.1"));
            Assert.IsFalse(choices.IsInUpdateAll(Update("1.1")), "it was skipped");
            choices.SetPolicy(Update("1.1"), Policy.Never);
            Assert.IsFalse(choices.IsInUpdateAll(Update("1.2")), "never tell me");
        }

        [TestMethod]
        public void SkippingOneAppLeavesTheOthersAlone()
        {
            var choices = new Choices();
            choices.Skip(Update("1.1"));
            Assert.AreEqual(Place.Update, choices.PlaceOf(Update("1.1", App("Another"))));
            Assert.AreEqual(Place.Update, choices.PlaceOf(Update("1.1", App("Sample", "Somebody Else"))));
        }

        [TestMethod]
        public void ANewProductCodeIsStillTheSameApp()
        {
            var choices = new Choices();
            choices.Skip(Update("1.1", App(code: "{1}")));
            Assert.AreEqual(Place.Skipped, choices.PlaceOf(Update("1.1", App(code: "{2}"))));
        }

        [TestMethod]
        public void NeverTellMeIsQuietAndCanBeUndone()
        {
            var choices = new Choices();
            choices.SetPolicy(Update("1.1"), Policy.Never);
            Assert.AreEqual(Place.Skipped, choices.PlaceOf(Update("9.0")));
            choices.BringBack(Update("1.1"));
            Assert.AreEqual(Place.Update, choices.PlaceOf(Update("9.0")));
            Assert.AreEqual(Policy.Ask, choices.PolicyOf(Update("1.1")));
        }

        [TestMethod]
        public void BringingBackKeepsInstallItForMe()
        {
            var choices = new Choices();
            choices.SetPolicy(Update("1.1"), Policy.Install);
            choices.Skip(Update("1.1"));
            choices.BringBack(Update("1.1"));
            Assert.AreEqual(Place.Update, choices.PlaceOf(Update("1.1")));
            Assert.AreEqual(Policy.Install, choices.PolicyOf(Update("1.1")));
        }

        static readonly Package Stable = new Package { Row = 1, Id = "Maker.Sample" }, Beta = new Package { Row = 2, Id = "Maker.Sample.Beta" };
        static Match Unsure => new Match { Package = Stable, Candidates = new[] { Stable, Beta }, Confidence = Confidence.Low };

        [TestMethod]
        public void TwoVersionLinesOfOneAppAreKeptApart()
        {
            CheckResult Python(string line, string next) => new CheckResult
            {
                App = App($"Python {line}.1 (64-bit)", "Python Software Foundation"), Status = Status.UpdateAvailable, NewVersion = next,
                Match = new Match { Package = new Package { Id = "Python.Python." + line }, Confidence = Confidence.High },
            };
            var choices = new Choices();
            choices.Skip(Python("3.13", "3.13.9"));
            Assert.AreEqual(Place.Skipped, choices.PlaceOf(Python("3.13", "3.13.9")));
            Assert.AreEqual(Place.Update, choices.PlaceOf(Python("3.12", "3.12.8")), "skipping one hid the other");
            var both = new[] { Python("3.13", "3.13.9"), Python("3.12", "3.12.8") };
            Assert.AreEqual(2, choices.TakeNews(both, Noon).Count);
            Assert.AreEqual(0, choices.TakeNews(both, Noon.AddDays(2)).Count, "the two took turns being news");
        }

        [TestMethod]
        public void AnAnswerIsUsedWithoutANewCheckAndCanBeTakenBack()
        {
            var found = new List<CheckResult> { Decider.Decide(App(), new Match { Package = Sample("1.5"), Candidates = new[] { Sample("1.5") }, Confidence = Confidence.Low }) };
            var choices = new Choices();
            Assert.AreEqual(Status.NeedsConfirmation, choices.Apply(found)[0].Status);
            choices.Confirm(App(), Sample("1.5"));
            Assert.AreEqual(Status.UpdateAvailable, choices.Apply(found)[0].Status);
            choices.LeaveAlone(App());
            Assert.AreEqual(Status.CantCheck, choices.Apply(found)[0].Status);
            choices.AskAgain(App());
            Assert.AreEqual(Status.NeedsConfirmation, choices.Apply(found)[0].Status);
        }

        static Package Sample(string version) => new Package { Row = 1, Id = "Maker.Sample", Name = "Sample", LatestVersion = version };

        [TestMethod]
        public void AnAnswerSettlesTheQuestion()
        {
            var choices = new Choices();
            Assert.IsFalse(choices.Answer(App(), Unsure).CanRaiseAlert);
            choices.Confirm(App(), Beta);
            var match = choices.Answer(App(), Unsure);
            Assert.AreSame(Beta, match.Package);
            Assert.IsTrue(match.CanRaiseAlert);
            choices.AskAgain(App());
            Assert.IsFalse(choices.Answer(App(), Unsure).CanRaiseAlert);
        }

        [TestMethod]
        public void AnAnswerNoLongerOnOfferIsAskedAgain()
        {
            var choices = new Choices();
            choices.Confirm(App(), new Package { Id = "Maker.Gone" });
            Assert.IsFalse(choices.Answer(App(), Unsure).CanRaiseAlert);
        }

        [TestMethod]
        public void LeavingAnAppAloneNeverAlerts()
        {
            var choices = new Choices();
            choices.Confirm(App(), Beta);
            choices.LeaveAlone(App());
            var match = choices.Answer(App(), Unsure);
            Assert.IsNull(match.Package);
            Assert.AreEqual(Status.CantCheck, Decider.Decide(App(), match).Status);
        }

        [TestMethod]
        public void AnAnswerNeverChangesASureMatch()
        {
            var choices = new Choices();
            choices.Confirm(App(), Beta);
            var sure = new Match { Package = Stable, Confidence = Confidence.High };
            Assert.AreSame(sure, choices.Answer(App(), sure));
        }

        [TestMethod]
        public void ChecksAreDueOnTime()
        {
            var choices = new Choices();
            Assert.IsTrue(choices.IsCheckDue(null, Noon));
            Assert.IsFalse(choices.IsCheckDue(Noon.AddHours(-23), Noon));
            Assert.IsTrue(choices.IsCheckDue(Noon.AddHours(-24), Noon));
            Assert.IsTrue(choices.IsCheckDue(Noon.AddDays(3), Noon), "the clock was put back");
            choices.CheckEveryHours = 0;
            Assert.IsFalse(choices.IsCheckDue(null, Noon));
        }

        [TestMethod]
        public void OneNotificationADayAndNeverTheSameNewsTwice()
        {
            var choices = new Choices();
            var first = new List<CheckResult> { Update("1.1") };
            Assert.AreEqual(1, choices.TakeNews(first, Noon).Count);
            Assert.AreEqual(0, choices.TakeNews(new[] { Update("1.2") }, Noon.AddHours(5)).Count, "a second one the same day");
            Assert.AreEqual(0, choices.TakeNews(first, Noon.AddDays(2)).Count, "old news");
            Assert.AreEqual(1, choices.TakeNews(new[] { Update("1.2") }, Noon.AddDays(2)).Count);
            choices.Notify = false;
            Assert.AreEqual(0, choices.TakeNews(new[] { Update("1.3") }, Noon.AddDays(9)).Count);
        }

        static void InAFolder(Action<string> test)
        {
            string folder = Path.Combine(Path.GetTempPath(), "burnish-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try { test(Path.Combine(folder, "choices.json")); }
            finally { Directory.Delete(folder, true); }
        }

        [TestMethod]
        public void ChoicesSurviveSavingTwice() => InAFolder(path =>
        {
            var choices = new Choices { Look = Look.Dark, Glass = true, RunInstallers = false, Notify = false, WaitDays = 7 };
            choices.Save(path);
            choices.Skip(Update("1.1"));
            choices.SetPolicy(Update("1.1", App("Another")), Policy.Install);
            choices.LeaveAlone(App("Third"));
            choices.Save(path);

            var back = Choices.Load(path);
            Assert.AreEqual(Look.Dark, back.Look);
            Assert.IsTrue(back.Glass);
            Assert.AreEqual(new Choices().LastAnnounced, back.LastAnnounced.ToUniversalTime());
            Assert.AreEqual(false, back.RunInstallers);
            Assert.IsFalse(back.Notify);
            Assert.AreEqual(7, back.WaitDays);
            Assert.AreEqual(Place.Skipped, back.PlaceOf(Update("1.1")));
            Assert.AreEqual(Policy.Install, back.PolicyOf(Update("1.1", App("Another"))));
            Assert.IsTrue(back.WasAnswered(App("Third")));
        });

        [TestMethod]
        public void AnOlderFileGetsDefaultsForWhatItLacks() => InAFolder(path =>
        {
            File.WriteAllText(path, "{\"Notify\":false}");
            var back = Choices.Load(path);
            Assert.IsFalse(back.Notify);
            Assert.AreEqual(24, back.CheckEveryHours);
            Assert.IsNull(back.RunInstallers);
            Assert.AreEqual(Place.Update, back.PlaceOf(Update("1.1")));
        });

        [TestMethod]
        public void AFileWithNothingWhereAListBelongsStillWorks() => InAFolder(path =>
        {
            File.WriteAllText(path, "{\"Skipped\":null,\"Policies\":null,\"LeftAlone\":null,\"Confirmed\":null,\"Announced\":null,\"CheckEveryHours\":2000000000}");
            var back = Choices.Load(path);
            Assert.AreEqual(Place.Update, back.PlaceOf(Update("1.1")));
            Assert.IsFalse(back.WasAnswered(App()));
            Assert.AreEqual(1, back.TakeNews(new[] { Update("1.1") }, Noon).Count);
            Assert.IsFalse(back.IsCheckDue(Noon, Noon.AddHours(1)));
        });

        [TestMethod]
        public void ADamagedFileIsPutAsideNotLost() => InAFolder(path =>
        {
            File.WriteAllText(path, "{\"Notify\":fal");
            Assert.IsTrue(Choices.Load(path).Notify);
            Assert.AreEqual("{\"Notify\":fal", File.ReadAllText(path + ".damaged"));
        });

        static Choices Unasked() => new Choices { UpdateWithoutAsking = true, RunInstallers = true };

        [TestMethod]
        public void WithoutAskingWaitsForTheReleaseToSettle()
        {
            var choices = Unasked();
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.1"), Noon.AddDays(-2), Noon));
            Assert.IsTrue(choices.IsTimeToInstall(Update("1.1"), Noon.AddDays(-3), Noon));
            choices.WaitDays = 7;
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.1"), Noon.AddDays(-3), Noon));
        }

        [TestMethod]
        public void WithoutADateTheWaitStartsWhenBurnishFirstSawIt()
        {
            var choices = Unasked();
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.1"), null, Noon), "never seen before");
            Assert.IsTrue(choices.See(new[] { Update("1.1") }, Noon));
            Assert.IsFalse(choices.See(new[] { Update("1.1") }, Noon.AddDays(1)), "nothing new to save");
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.1"), null, Noon.AddDays(2)));
            Assert.IsTrue(choices.IsTimeToInstall(Update("1.1"), null, Noon.AddDays(3)));
            Assert.IsTrue(choices.See(new[] { Update("1.2") }, Noon.AddDays(3)));
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.2"), null, Noon.AddDays(3)), "a newer one waits again");
            Assert.IsTrue(choices.See(new CheckResult[0], Noon.AddDays(4)));
            Assert.AreEqual(0, choices.Seen.Count);
        }

        [TestMethod]
        public void WithoutAskingStillLeavesTheseToThePerson()
        {
            DateTime? old = Noon.AddDays(-30);
            Assert.IsFalse(new Choices { RunInstallers = true }.IsTimeToInstall(Update("1.1"), old, Noon), "it is off");
            Assert.IsFalse(new Choices { UpdateWithoutAsking = true, RunInstallers = false }.IsTimeToInstall(Update("1.1"), old, Noon), "the person wants to see each installer");
            var choices = Unasked();
            var major = Update("2.0");
            major.IsMajorUpgrade = true;
            Assert.IsFalse(choices.IsTimeToInstall(major, old, Noon), "may cost money");
            var readOnly = Update("1.1");
            readOnly.Offer = new Offer { Kind = OfferKind.Community };
            readOnly.UsesOffer = true;
            Assert.IsFalse(choices.IsTimeToInstall(readOnly, old, Noon));
            choices.Skip(Update("1.1"));
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.1"), old, Noon));
            choices.SetPolicy(Update("1.2"), Policy.Never);
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.2"), old, Noon));
        }

        [TestMethod]
        public void OneAppCanBeInstalledWithoutAsking()
        {
            var choices = new Choices();
            choices.SetPolicy(Update("1.1"), Policy.Install);
            Assert.IsTrue(choices.IsTimeToInstall(Update("1.1"), Noon.AddDays(-3), Noon));
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.1"), Noon, Noon), "the wait counts here too");
            Assert.IsFalse(choices.IsTimeToInstall(Update("1.1", App("Another")), Noon.AddDays(-3), Noon));
        }

        [TestMethod]
        public void WhatFailedUnaskedIsNotTriedAgain()
        {
            var choices = Unasked();
            choices.Fail(Update("1.1"));
            Assert.IsFalse(choices.WillInstall(Update("1.1")));
            Assert.IsTrue(choices.WillInstall(Update("1.2")));
        }

        [TestMethod]
        public void BurnishLooksForItselfOnceADay()
        {
            var choices = new Choices();
            Assert.IsTrue(choices.IsTimeToLookForBurnish(Noon));
            choices.LookedForBurnish = Noon;
            Assert.IsFalse(choices.IsTimeToLookForBurnish(Noon.AddHours(23)));
            Assert.IsTrue(choices.IsTimeToLookForBurnish(Noon.AddHours(24)));
            Assert.IsTrue(choices.IsTimeToLookForBurnish(Noon.AddHours(-1)), "the clock was put back");
            choices.KeepBurnishUpdated = false;
            Assert.IsFalse(choices.IsTimeToLookForBurnish(Noon.AddDays(9)));
        }

        [TestMethod]
        public void GoingBackSkipsTheVersionTheWayUpdatesAreCounted()
        {
            var package = new Package { Id = "Maker.Sample", Name = "Sample", LatestVersion = "2.3", ListedMin = "10.5", ListedMax = "10.5" };
            CheckResult At(string listed, Status status, string next = null) => new CheckResult
            {
                App = new InstalledApp { Name = "Sample", Publisher = "Maker", ListedVersion = listed }, Status = status, NewVersion = next,
                Match = new Match { Package = package, Confidence = Confidence.High },
            };
            var choices = new Choices();
            choices.SkipAfterGoingBack(At("10.5", Status.UpToDate));
            Assert.AreEqual(Place.Skipped, choices.PlaceOf(At("10.4", Status.UpdateAvailable, "2.3")));
            Assert.AreEqual(Place.Update, choices.PlaceOf(At("10.4", Status.UpdateAvailable, "2.4")));
            package.ListedMax = package.ListedMin = "";
            choices.SkipAfterGoingBack(At("2.3", Status.UpToDate));
            Assert.AreEqual(Place.Skipped, choices.PlaceOf(At("2.2", Status.UpdateAvailable, "2.3")));
        }
    }
}
