using System;
using System.Collections.Generic;
using System.Drawing;

namespace Bugi
{
    /// <summary>
    /// 하루 일과·일정 장면(DailyRoutine · DayDirector)을 친구 몸짓으로 옮긴다.
    /// 새 동작 두 가지: 서서 꾸벅꾸벅 졸기(눈은 가이드북 p16 평온→수면, 깰 땐 점 눈, 고개 기울임 12° 이하 p17)와
    /// 퇴근 가방 메기(가이드북 p20 크로스백). 나머지는 이미 있는 응용동작·쉬는 자세를 쓴다.
    /// </summary>
    internal sealed partial class Pet
    {
        private static readonly Dictionary<string, RestPose> RestKinds = new Dictionary<string, RestPose>
        {
            { "sit", RestPose.Sit }, { "sleep", RestPose.Sleep }, { "daydream", RestPose.Daydream }, { "stretch", RestPose.Stretch }, { "lie", RestPose.Lie },
            { "mine", RestPose.Mine }, { "search", RestPose.Search }, { "selfie", RestPose.Selfie }, { "cool", RestPose.Cool }, { "guide", RestPose.Guide },
            { "bow", RestPose.Bow }, { "idcard", RestPose.IdCard }, { "flag", RestPose.Flag }, { "doze", RestPose.Doze }, { "packup", RestPose.PackUp },
        };

        /// <summary>동작 이름("sit", "skit:Busy", "scratch" …)으로 쉬는 자세·응용동작·멈춤 몸짓을 시작한다. 모르는 이름이면 false.</summary>
        internal bool StartKind(IWorld w, string kind, double baseSeconds)
        {
            if (string.IsNullOrEmpty(kind)) return false;
            if (kind.StartsWith("skit:"))
            {
                Skit sk;
                if (!Enum.TryParse(kind.Substring(5), out sk) || !Enum.IsDefined(typeof(Skit), sk)) return false;
                BeginSkit(w, sk); return true;
            }
            int act = kind == "scratch" ? 1 : kind == "cross" ? 2 : kind == "wave" ? 7 : 0;
            if (act > 0) { SetState(PetState.Pause, w); pauseAct = act; stateDur = 3.2; return true; }
            RestPose pose;
            if (!RestKinds.TryGetValue(kind, out pose)) return false;
            BeginRestPose(w, pose, baseSeconds);
            return true;
        }

        /// <summary>혼자 쉴 때 일과에 맞는 동작을 고른다. 고르지 않았으면 false(원래 무작위 고르기).</summary>
        private bool BeginRoutineRest(IWorld w, double baseSeconds)
        {
            string kind = DailyRoutine.PickRest(Art.Id, w.Rng);
            if (kind == null) return false;
            RestPose pose;
            if (RestKinds.TryGetValue(kind, out pose) && pose == lastRestPose) return false;            // 같은 자세가 이어지면 멈춘 것처럼 보인다
            if (PlayOptions.IsFocus(DateTime.Now) && kind.StartsWith("skit:") && kind != "skit:Busy") return false;   // 얌전 모드엔 차분한 동작만
            return StartKind(w, kind, baseSeconds);
        }

        /// <summary>하루 일과·일정 장면: 동작을 하며 말풍선으로 한마디. 지금 보여 줄 수 없는 상태면 false.</summary>
        internal bool PlayScene(IWorld w, string kind, string line, double seconds)
        {
            switch (State)
            {
                case PetState.Drag: case PetState.Falling: case PetState.Thrown: case PetState.PilotRise: case PetState.Chat:
                case PetState.Gather: case PetState.WaitHome: case PetState.Cheer: case PetState.SecretDance: case PetState.Dizzy: case PetState.Sleep: case PetState.Waking:
                    return false;
            }
            bool onWall = State == PetState.Wall || State == PetState.Ceiling || State == PetState.WindowClimb || State == PetState.Climb;
            mouseGrace = w.Now + 8; hoverSince = -1;
            if (!onWall && !IsWeakHungry && !string.IsNullOrEmpty(kind)) StartKind(w, kind, 8);
            if (!string.IsNullOrEmpty(line)) { Bubble = line; BubbleUntil = w.Now + seconds; }
            DelayIdle(w);
            return true;
        }

        /// <summary>크로스백(p20)을 멘 모습: 가방 메기 동작 중(끈을 건 뒤부터)이거나 퇴근 준비를 마친 뒤.</summary>
        internal bool ShowsRoutineBag
        {
            get
            {
                if (State == PetState.Resting && restPose == RestPose.PackUp) return StateT > .8;
                return DailyRoutine.Applies && DailyRoutine.BagOn;
            }
        }

        /// <summary>서서 꾸벅꾸벅: 눈이 스르르 감기며 고개가 떨어지다가 화들짝 깨어 고개를 털고, 다시 졸기를 되풀이한다.</summary>
        private void DozePose(Pose P, double t)
        {
            IdleBase(P, animT, false);
            double cyc = (t % 3.4) / 3.4, x;
            if (cyc < .68) x = Ease(cyc / .68);
            else if (cyc < .76) x = 1 - Ease((cyc - .68) / .08);
            else x = 0;
            bool jolt = cyc >= .68 && cyc < .92;
            if (jolt) { P.Eyes = EyeStyle.Wide; P.OpenL = P.OpenR = 1; P.PupilR = .8f; }
            else if (x > .55) { P.Eyes = EyeStyle.Closed; P.OpenL = P.OpenR = 0; }
            else if (x > .18) { P.Eyes = EyeStyle.Half; P.OpenL = P.OpenR = 1; }
            P.HeadTilt = F(11 * x - 1); P.HeadY = F(2.5 * x); P.Lean = F(2 * x); P.Look = F(-.1 + x * .05); P.Gy = F(.4 * x);
            P.Breath = F(Math.Sin(t * 1.6) * 1.2); P.Beak = 0;
            P.WingLA = F(Lerp(P.WingLA, 30, x)); P.WingRA = F(Lerp(P.WingRA, 30, x)); P.WingLB = F(Lerp(P.WingLB, 20, x)); P.WingRB = F(Lerp(P.WingRB, 20, x));
            P.Tuft = F(x * 6); P.TuftWave = 2; P.TuftPhase = F(t * 1.2); P.GlassTilt = F(x * 5);
            if (jolt)
            {
                double sh = Math.Sin((cyc - .68) / .24 * Math.PI * 4) * (1 - (cyc - .68) / .24);
                P.HeadTilt += F(sh * 5); P.Tuft += F(sh * 14); P.BodyX = F(sh * 1.2);
            }
        }

        /// <summary>퇴근 가방 메기: 날개로 끈을 어깨에 걸고(가방이 나타남) 가방을 톡톡 두드린 뒤 신나서 들썩인다.</summary>
        private void PackUpPose(Pose P, ref Look L, double t)
        {
            IdleBase(P, animT, false);
            double reach = Window(t, .1, 1.4, .35);
            P.WingRTo = new PointF(Lerp(262, 236, reach), Lerp(214, 150, reach));
            P.HeadTilt += F(-5 * reach); P.Look = Lerp(P.Look, .3, reach); P.Gx = Lerp(0, .6, reach); P.Gy = Lerp(0, .5, reach);
            if (t > 1.4)
            {
                double e = Window(t, 1.4, extraDuration - .3, .3), bounce = Math.Abs(Math.Sin((t - 1.4) * 6));
                P.Eyes = EyeStyle.Happy; P.OpenL = P.OpenR = 1; P.Beak = F(.18 * bounce * e); P.Blush = F(.3 * e);
                P.WingLTo = new PointF(Lerp(138, 162, e), F(Lerp(214, 206, e) + Math.Sin(t * 12) * 4 * e));
                P.WingRA = Lerp(P.WingRA, 110 + Math.Sin(t * 10) * 16, e); P.WingRB = Lerp(P.WingRB, 104, e);
                P.Tuft = F(P.Tuft - 6 * bounce * e); P.TuftWave = 6; P.TuftPhase = F(t * 12);
                L.HopY = F(-bounce * 4 * S * e);
            }
        }
    }
}
