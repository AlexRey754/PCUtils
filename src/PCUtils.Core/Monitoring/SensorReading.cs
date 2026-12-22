namespace PCUtils.Core.Monitoring;

public enum DeviceKind { Cpu, Gpu, Storage }

public enum MetricKind { Temperature, Load }

/// <param name="DeviceId">Уникален, в отличие от названия: в ПК бывает два одинаковых диска.</param>
public sealed record SensorReading(DeviceKind Device, string DeviceId, string DeviceName, MetricKind Metric, string Name, double Value);
