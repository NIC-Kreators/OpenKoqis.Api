using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using OpenKoqis.Demo.Persistence;
using OpenKoqis.Shared.HttpApi.Authorization;

namespace OpenKoqis.Demo.Endpoints;

internal static class DemoEndpoints
{
    public const string DefaultBinName = "IITU SmartBin-01";
    public const string DefaultDeviceKey = "smartbin-01";
    public const string DefaultDeviceName = "SmartBin-01 ESP32";
    public const string DefaultAddress = "34/1 Manas St, Almaty (IITU)";
    public const double DefaultLatitude = 43.235146;
    public const double DefaultLongitude = 76.909746;

    public static IEndpointRouteBuilder MapDemoEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/demo").WithTags("Demo");

        group.MapPost("/iitu", CreateIituBinAndDevice)
            .AllowAnonymous()
            .WithName("CreateIituDemoBin")
            .WithSummary("1-click create IITU bin & device")
            .WithDescription(
                "Creates a demo bin placed at IITU (International Information Technology University, Almaty) "
                + "together with its linked ESP32 device in one click. All request body fields are optional; "
                + "if a device with the same key already exists, the existing bin and device are returned.")
            .Produces<DemoBinResponse>(StatusCodes.Status201Created)
            .Produces<DemoBinResponse>(StatusCodes.Status200OK);

        group.MapGet("/bins", GetDemoBins)
            .RequireCaller()
            .WithName("GetDemoBins")
            .WithSummary("List demo bins")
            .WithDescription("Returns all demo bins with their IITU coordinates, linked device, and latest telemetry.")
            .Produces<IReadOnlyList<DemoBinResponse>>();

        group.MapGet("/bins/{id:guid}", GetDemoBinById)
            .RequireCaller()
            .WithName("GetDemoBinById")
            .WithSummary("Get demo bin details & telemetry history")
            .WithDescription("Returns a single demo bin, its linked device, latest telemetry, and recent telemetry readings.")
            .Produces<DemoBinDetailsResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/bins/{id:guid}", DeleteDemoBin)
            .RequireCaller()
            .WithName("DeleteDemoBin")
            .WithSummary("Delete demo bin")
            .WithDescription("Deletes a demo bin together with its linked device and telemetry history.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/reset", ResetDemo)
            .AllowAnonymous()
            .WithName("ResetDemo")
            .WithSummary("Reset all demo data")
            .WithDescription("Deletes all demo bins, devices, and telemetry readings.")
            .Produces(StatusCodes.Status204NoContent);

        return api;
    }

    private static async Task<IResult> CreateIituBinAndDevice(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CreateIituDemoRequest? request,
        DemoDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var deviceKey = string.IsNullOrWhiteSpace(request?.DeviceKey)
            ? DefaultDeviceKey
            : request.DeviceKey.Trim().ToLowerInvariant();

        var existingDevice = await dbContext.Devices
            .AsNoTracking()
            .Include(d => d.Bin)
            .FirstOrDefaultAsync(d => d.DeviceKey == deviceKey, cancellationToken);

        if (existingDevice is not null)
        {
            return TypedResults.Ok(MapBin(existingDevice.Bin, existingDevice));
        }

        var now = DateTimeOffset.UtcNow;
        var binId = Guid.CreateVersion7();
        var deviceId = Guid.CreateVersion7();

        var bin = new DemoBin
        {
            Id = binId,
            Name = string.IsNullOrWhiteSpace(request?.Name) ? DefaultBinName : request.Name.Trim(),
            Address = string.IsNullOrWhiteSpace(request?.Address) ? DefaultAddress : request.Address.Trim(),
            Latitude = request?.Latitude ?? DefaultLatitude,
            Longitude = request?.Longitude ?? DefaultLongitude,
            CreatedAt = now,
        };

        var device = new DemoDevice
        {
            Id = deviceId,
            DeviceKey = deviceKey,
            Name = string.IsNullOrWhiteSpace(request?.DeviceName) ? DefaultDeviceName : request.DeviceName.Trim(),
            BinId = binId,
            CreatedAt = now,
            Bin = bin,
        };

        bin.Device = device;

        dbContext.Bins.Add(bin);
        await dbContext.SaveChangesAsync(cancellationToken);

        return TypedResults.Created($"/api/v1/demo/bins/{bin.Id}", MapBin(bin, device));
    }

    private static async Task<IResult> GetDemoBins(
        DemoDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var bins = await dbContext.Bins
            .AsNoTracking()
            .Include(b => b.Device)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync(cancellationToken);

        IReadOnlyList<DemoBinResponse> response = [.. bins.Select(b => MapBin(b, b.Device))];
        return TypedResults.Ok(response);
    }

    private static async Task<IResult> GetDemoBinById(
        Guid id,
        [FromQuery] int? limit,
        DemoDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var bin = await dbContext.Bins
            .AsNoTracking()
            .Include(b => b.Device)
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

        if (bin is null)
        {
            return TypedResults.Problem(
                title: "Demo bin not found",
                detail: $"Demo bin '{id}' was not found.",
                statusCode: StatusCodes.Status404NotFound);
        }

        var take = Math.Clamp(limit ?? 50, 1, 200);
        var readings = await dbContext.TelemetryReadings
            .AsNoTracking()
            .Where(r => r.BinId == id)
            .OrderByDescending(r => r.ReceivedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

        var response = new DemoBinDetailsResponse(
            bin.Id,
            bin.Name,
            bin.Address,
            bin.Latitude,
            bin.Longitude,
            bin.Device is null ? null : MapDevice(bin.Device),
            MapLatestTelemetry(bin),
            [.. readings.Select(MapReading)],
            bin.CreatedAt);

        return TypedResults.Ok(response);
    }

    private static async Task<IResult> DeleteDemoBin(
        Guid id,
        DemoDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var bin = await dbContext.Bins.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
        if (bin is null)
        {
            return TypedResults.Problem(
                title: "Demo bin not found",
                detail: $"Demo bin '{id}' was not found.",
                statusCode: StatusCodes.Status404NotFound);
        }

        dbContext.Bins.Remove(bin);
        await dbContext.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ResetDemo(
        DemoDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await dbContext.TelemetryReadings.ExecuteDeleteAsync(cancellationToken);
        await dbContext.Devices.ExecuteDeleteAsync(cancellationToken);
        await dbContext.Bins.ExecuteDeleteAsync(cancellationToken);

        return TypedResults.NoContent();
    }

    private static DemoBinResponse MapBin(DemoBin bin, DemoDevice? device)
        => new(
            bin.Id,
            bin.Name,
            bin.Address,
            bin.Latitude,
            bin.Longitude,
            device is null ? null : MapDevice(device),
            MapLatestTelemetry(bin),
            bin.CreatedAt);

    private static DemoDeviceResponse MapDevice(DemoDevice device)
        => new(
            device.Id,
            device.DeviceKey,
            device.Name,
            $"devices/{device.DeviceKey}/telemetry",
            device.LastSeenAt,
            device.CreatedAt);

    private static DemoTelemetrySnapshotResponse? MapLatestTelemetry(DemoBin bin)
        => bin.LastTelemetryAt is null
            ? null
            : new DemoTelemetrySnapshotResponse(
                bin.FillPercent ?? -1,
                bin.DistanceCm ?? -1,
                bin.FillState ?? "error",
                bin.SmokeRaw ?? 0,
                bin.SmokeBaseline ?? -1,
                bin.SmokeState ?? "warmup",
                bin.WarmupLeftSeconds ?? 0,
                bin.UptimeSeconds ?? 0,
                bin.LastTelemetryAt.Value);

    private static DemoTelemetrySnapshotResponse MapReading(DemoTelemetryReading reading)
        => new(
            reading.FillPercent,
            reading.DistanceCm,
            reading.FillState,
            reading.SmokeRaw,
            reading.SmokeBaseline,
            reading.SmokeState,
            reading.WarmupLeftSeconds,
            reading.UptimeSeconds,
            reading.ReceivedAt);
}
