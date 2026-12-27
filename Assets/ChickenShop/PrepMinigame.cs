using UnityEngine;

internal sealed class PrepMinigame
{
    internal enum Mode { Whole, Circle, Boneless, FoldBox, PrepBag, PackBox, PackBag }

    private readonly Mode mode;
    private int phase, repetitions, previousDirection;
    private float hold, travel, angle;
    private const int MixingTurns = 4;
    private const float MixingDegrees = MixingTurns * 360f;
    private static readonly string MixingPrompt = $"좌클릭을 누르고 방향에 상관없이 {MixingTurns}바퀴 저으세요.";
    internal float TurnRadians { get; private set; }
    internal bool Mixing => mode == Mode.Circle;
    private Vector2 position = new(.075f, 0);
    private const float MetersPerPixel = .0016f;
    internal Vector2 Motion => position;
    internal bool ShowsBox => mode is Mode.FoldBox or Mode.PackBox;
    internal bool ShowsBag => mode is Mode.PrepBag or Mode.PackBag;
    internal bool FoldingBox => mode == Mode.FoldBox;
    internal int FoldedFlaps => repetitions;
    internal float FlapProgress => Mathf.Clamp01(travel / 150f);
    internal float LidProgress => mode == Mode.PackBox && phase == 1 ? Mathf.Clamp01(travel / 220f) : 0;

    internal PrepMinigame(Mode mode) => this.mode = mode;

    internal string Prompt => mode switch
    {
        Mode.Whole => phase == 0 ? "닭을 아래로 내려 반죽에 담그세요." :
            phase == 1 ? "닭을 위로 들어 올리세요." : $"좌우로 반죽을 털어내세요. {repetitions}/6",
        Mode.Circle => MixingPrompt,
        Mode.Boneless => "왼쪽 클릭을 누르고 오른쪽으로 끌어 봉지를 뜯으세요.",
        Mode.FoldBox => $"왼쪽 클릭을 누른 채 위로 끌어 날개를 접으세요. {repetitions}/4",
        Mode.PrepBag => phase == 0 ? "마우스를 아래로 움직여 종이봉투를 넣으세요." : $"왼쪽 클릭으로 소금을 넣으세요. {repetitions}/3",
        Mode.PackBox => phase == 0 ? "닭을 아래로 내려 상자에 담으세요." : "계속 아래로 움직여 뚜껑을 닫으세요.",
        _ => "닭을 아래로 내려 봉투에 넣으세요."
    };

    internal float Progress => mode switch
    {
        Mode.Whole => phase == 0 ? hold / .4f * .25f : phase == 1 ? .25f + travel / .22f * .25f : .5f + repetitions / 12f,
        Mode.Circle => Mathf.Clamp01(angle / MixingDegrees),
        Mode.Boneless => travel / 320f,
        Mode.FoldBox => (repetitions + travel / 150f) / 4f,
        Mode.PrepBag => phase == 0 ? travel / .6f : .5f + repetitions / 6f,
        Mode.PackBox => phase == 0 ? travel / .6f : .5f + travel / 440f,
        _ => travel / .30f
    };

    internal bool Advance(Vector2 delta, bool held, bool pressed, float dt)
    {
        switch (mode)
        {
            case Mode.Whole:
                if (phase == 0)
                {
                    position.y = Mathf.Clamp(position.y + delta.y * MetersPerPixel, -.16f, .10f);
                    hold = position.y <= -.06f ? hold + dt : 0;
                    if (hold >= .4f) phase++;
                }
                else if (phase == 1)
                {
                    travel = Mathf.Max(0, travel + delta.y * MetersPerPixel);
                    position.y = Mathf.Min(.22f, travel);
                    if (travel >= .22f) { phase++; travel = 0; }
                }
                else if (Mathf.Abs(delta.x) > .1f)
                {
                    int direction = delta.x > 0 ? 1 : -1;
                    if (direction != previousDirection)
                    {
                        if (travel >= 30) repetitions++;
                        previousDirection = direction;
                        travel = 0;
                    }
                    travel += Mathf.Abs(delta.x);
                    position.x = Mathf.Clamp(position.x + delta.x * MetersPerPixel, -.18f, .18f);
                }
                return repetitions >= 6;
            case Mode.Circle:
                TurnRadians = 0;
                if (!held) return false;
                Vector2 next = Vector2.ClampMagnitude(position + delta * MetersPerPixel, .11f);
                // A straight stroke through the center must not count as a half turn.
                if (position.sqrMagnitude > .0004f && next.sqrMagnitude > .0004f &&
                    Vector2.Dot(position, next) >= 0)
                {
                    float step = Mathf.Atan2(position.x * next.y - position.y * next.x, Vector2.Dot(position, next));
                    TurnRadians = step;
                    angle += Mathf.Abs(step) * Mathf.Rad2Deg;
                }
                position = next;
                return angle >= MixingDegrees - .001f;
            case Mode.Boneless:
                if (held) travel = Mathf.Max(0, travel + delta.x);
                return travel >= 320;
            case Mode.FoldBox:
                if (held) travel = Mathf.Max(0, travel + delta.y);
                if (travel >= 150) { repetitions++; travel = 0; }
                return repetitions == 4;
            case Mode.PrepBag:
                if (phase == 0)
                {
                    travel = Mathf.Max(0, travel - delta.y * MetersPerPixel);
                    if (travel >= .30f) phase++;
                }
                else if (pressed) repetitions++;
                return repetitions == 3;
            case Mode.PackBox:
                travel = Mathf.Max(0, travel - delta.y * (phase == 0 ? MetersPerPixel : 1));
                if (phase == 1) return travel >= 220;
                if (travel >= .30f) { phase++; travel = 0; }
                return false;
            default:
                travel = Mathf.Max(0, travel - delta.y * MetersPerPixel);
                return travel >= .30f;
        }
    }
}
