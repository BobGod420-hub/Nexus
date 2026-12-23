static class LightingTests
{
    sealed class Backlight : IWire
    {
        public bool RejectBrightness;
        public int EffectWrites;
        public byte Level = 128;
        byte[] current = [1, 5, 3, 0, 0, 0];
        public byte[] Exchange(byte group, byte cmd, byte len, params byte[] args)
        {
            if (group != 15) throw new InvalidOperationException();
            switch (cmd)
            {
                case 0x84: return [1, 5, Level];
                case 4:
                    if (RejectBrightness) throw new IOException("0F/04 • failure");
                    Level = args[2];
                    return args;
                case 2:
                    EffectWrites++;
                    current = args.ToArray();
                    return args;
                case 0x82:
                    var reply = new byte[12];
                    current.CopyTo(reply, 0);
                    if (reply[2] == 2) reply[3] = 0;
                    return reply;
                default: throw new InvalidOperationException();
            }
        }
    }

    public static void Run(string folder, Action<bool> check)
    {
        var keyboard = new Ornata();
        var mouse = new Basilisk();
        check(keyboard.Effects.SequenceEqual(new[] { Effect.Static, Effect.Breathing, Effect.Spectrum, Effect.Off }));
        check(mouse.Effects.Count == 6);
        foreach (var mode in mouse.Effects)
        {
            var effect = mouse.Plan(new Profile { Mouse = mode }).Last();
            check(effect.Desired is [1, 1, var id, ..] && id == (byte)mode);
        }
        var fake = new Backlight();
        foreach (var mode in new[] { Effect.Wave, Effect.Reactive })
        {
            var target = new Profile
            {
                Mouse = mode,
                Keyboard = mode,
                Sync = mode == Effect.Wave,
                MouseBrightness = 55,
                KeyboardBrightness = 50
            };
            try
            {
                keyboard.Transfer(fake, target, "Apply", folder, () => false);
                throw new Exception("Missing partial failure");
            }
            catch (ApplyException e)
            {
                check(e.Message.Contains("Partial success") && e.Message.Contains("0F/02") &&
                    e.Message.Contains("Verified Brightness") && fake.EffectWrites == 0);
            }
        }
        fake.RejectBrightness = true;
        try
        {
            keyboard.Transfer(fake, new Profile { KeyboardBrightness = 75, Keyboard = Effect.Breathing }, "Apply", folder, () => false);
            throw new Exception("Brightness failure missing");
        }
        catch (ApplyException e)
        {
            check(e.Message.Contains("0F/04") && e.Message.Contains("Verified Effect Breathing") && fake.EffectWrites == 1);
        }
        var rejected = Wire.Frame(15, 2, 6, 1, 5, 4, 1, 40, 0);
        rejected[0] = 5;
        try
        {
            Wire.Decode(rejected, 15, 2, 6);
            throw new Exception("Unsupported effect accepted");
        }
        catch (IOException e) { check(e.Message.Contains("not supported") && e.Message.Contains("0F/02")); }
    }
}
