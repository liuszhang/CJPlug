using CJ.Plug.Models.Station;
using Microsoft.EntityFrameworkCore;
using Serilog;
using CJCore.Modules.Data;

public class StationManageService:IStationManageService, IStationOnlineStateWriter
{
    private readonly DataDbContext _dbContext;

    public StationManageService(DataDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IEnumerable<Station>?> GetAllStationsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _dbContext.Set<Station>().ToListAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.ToString());
            return null;
        }
    }
    public Task<Station?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();

    }
    public async Task<Station?> GetByStationIpAsync(string stationIp, CancellationToken cancellationToken = default)
    {
        string decodedIp = Uri.UnescapeDataString(stationIp);
        //Log.Information($"反转义后的IP为：{decodedIp}");
        return await _dbContext.Set<Station>()
            .FirstOrDefaultAsync(e => e.StationIp == decodedIp.TrimEnd('/'), cancellationToken);
    }
    public async Task UpsertOnlineStationAsync(
        string stationIp, string status, string toolsRootPath,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var normalizedIp = stationIp?.TrimEnd('/') ?? "";
            if (string.IsNullOrEmpty(normalizedIp))
                return;

            var isOnline = string.Equals(status, "running", StringComparison.OrdinalIgnoreCase);
            var now = DateTime.Now.ToString();
            var station = await _dbContext.Set<Station>()
                .FirstOrDefaultAsync(s => s.StationIp == normalizedIp, cancellationToken);
            if (station == null)
            {
                station = new Station
                {
                    StationIp = normalizedIp,
                    StationName = normalizedIp,
                    StationStatus = status,
                    IsStarted = isOnline,
                    IsOnline = isOnline,
                    UpdateTime = now,
                    StationBasePath = toolsRootPath ?? "",
                    StationCategory = "Windows",
                };
                _dbContext.Set<Station>().Add(station);
                Log.Information($"图站 {normalizedIp} 不存在，已 Create 新图站，状态为 {status}");
            }
            else
            {
                station.StationStatus = status;
                station.IsStarted = isOnline;
                station.IsOnline = isOnline;
                station.UpdateTime = now;
                if (!string.IsNullOrEmpty(toolsRootPath))
                    station.StationBasePath = toolsRootPath;
                Log.Information($"图站 {normalizedIp} 状态 Updated 为 {status}");
            }
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[UpsertOnlineStation] 更新图站在线状态失败 ({stationIp}): {ex}");
        }
    }

    public async Task<Station?> CreateStationAsync(Station newStation, CancellationToken cancellationToken = default)
    {
        try
        {
            //MyCon1sole.WriteLine($"创建新的图站，IP为：{newToolAgentToolConfig.ToolAgentHostIp}");
            _dbContext.Set<Station>().Add(newStation);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return newStation;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.ToString());
        }
        return null;
    }
    public async Task<bool> DeleteStationAsync(int StationId, CancellationToken cancellationToken = default)
    {
        _dbContext.Set<Station>().Remove(new Station { Id = StationId });
        return await _dbContext.SaveChangesAsync(cancellationToken) > 0;

    }
    public async Task<Station?> UpdateStationAsync(Station updatedStation, CancellationToken cancellationToken = default)
    {
        //await _context.Database.EnsureCreatedAsync(cancellationToken);
        var existingStation = await _dbContext.Set<Station>().FindAsync(new object[] { updatedStation.Id }, cancellationToken);
        if (existingStation == null)
        {
            await CreateStationAsync(updatedStation);
            return updatedStation;
        }
        // 更新实体的属性
        //var json =JsonSerializer.Serialize(updatedPlug);
        //existingPlug = JsonSerializer.Deserialize<Plug>(json);
        existingStation.StationIp = updatedStation.StationIp;
        existingStation.StationName = updatedStation.StationName;
        existingStation.StationStatus = updatedStation.StationStatus;
        existingStation.StationCategory = updatedStation.StationCategory;
        existingStation.StationBasePath = updatedStation.StationBasePath;
        existingStation.IsStarted = updatedStation.IsStarted;
        existingStation.UpdateTime = updatedStation.UpdateTime;
        existingStation.GuacamoleConnectionId = updatedStation.GuacamoleConnectionId;
        existingStation.GuacamoleProtocol = updatedStation.GuacamoleProtocol;
        existingStation.GuacamolePort = updatedStation.GuacamolePort;
        existingStation.GuacamoleUsername = updatedStation.GuacamoleUsername;
        existingStation.GuacamolePassword = updatedStation.GuacamolePassword;
        existingStation.GuacamoleEnabled = updatedStation.GuacamoleEnabled;


        _dbContext.Entry(existingStation).State = EntityState.Modified;
        await _dbContext.SaveChangesAsync(cancellationToken);
        return existingStation;
    }
}

