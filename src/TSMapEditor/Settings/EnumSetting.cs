using Rampastring.Tools;
using Rampastring.Tools.IniSettings;
using System;

namespace TSMapEditor.Settings;

public class EnumSetting<T> : SettingBase<T> where T : struct, Enum
{
    public EnumSetting(string section, string key, T defaultValue) : base(section, key, defaultValue)
    {
    }

    protected override T GetValueFromString(string iniValue)
    {
        if (Enum.TryParse(iniValue, out T result) && Enum.IsDefined(result))
            return result;

        Logger.Log($"{nameof(EnumSetting<T>)}.{nameof(GetValueFromString)}: Invalid enum value " + iniValue);
        return DefaultValue;
    }

    protected override string GetValueString(T value)
    {
        return value.ToString();
    }
}