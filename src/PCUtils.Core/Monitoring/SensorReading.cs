namespace PCUtils.Core.Monitoring;

public enum DeviceKind { Cpu, Gpu, Memory, Storage, Other }

public enum MetricKind { Temperature, Load, Fan, Clock, Power, Voltage, Data, Other }

/// <param name="DeviceId">Уникален, в отличие от названия: в ПК бывает два одинаковых диска.</param>
public sealed record SensorReading(DeviceKind Device, string DeviceId, string DeviceName, MetricKind Metric, string Name, double Value)
{
    public string Unit => Metric switch
    {
        MetricKind.Temperature => "°C",
        MetricKind.Load => "%",
        MetricKind.Fan => "об/мин",
        MetricKind.Clock => "МГц",
        MetricKind.Power => "Вт",
        MetricKind.Voltage => "В",
        _ => "",
    };
}
