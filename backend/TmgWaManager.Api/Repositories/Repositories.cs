using Microsoft.EntityFrameworkCore;
using TmgWaManager.Api.Data;
using TmgWaManager.Api.Entities;

namespace TmgWaManager.Api.Repositories;

public interface IRepository<T> where T : EntityBase
{
    Task<T?> GetByIdAsync(int id);
    Task<T?> FindAsync(Func<T, bool> predicate);
    IQueryable<T> Query();
    Task AddAsync(T entity);
    Task AddRangeAsync(IEnumerable<T> entities);
    void Update(T entity);
    void Remove(T entity);
    Task<int> SaveChangesAsync();
}

public class Repository<T> : IRepository<T> where T : EntityBase
{
    protected readonly TmgWaManagerDbContext Db;
    protected readonly DbSet<T> Set;

    public Repository(TmgWaManagerDbContext db)
    {
        Db = db;
        Set = db.Set<T>();
    }

    public Task<T?> GetByIdAsync(int id) => Set.FirstOrDefaultAsync(x => x.Id == id);
    public Task<T?> FindAsync(Func<T, bool> predicate) => Task.FromResult(Set.FirstOrDefault(predicate));
    public IQueryable<T> Query() => Set.AsQueryable();
    public async Task AddAsync(T entity) => await Set.AddAsync(entity);
    public async Task AddRangeAsync(IEnumerable<T> entities) => await Set.AddRangeAsync(entities);
    public void Update(T entity) => Set.Update(entity);
    public void Remove(T entity) => Set.Remove(entity);
    public Task<int> SaveChangesAsync() => Db.SaveChangesAsync();
}

public interface IContactRepository : IRepository<Contact>
{
    Task<Contact?> GetByPhoneAsync(string phone);
    Task<Contact?> GetWithGroupsAsync(int id);
    Task<List<Contact>> GetEligibleByIdsAsync(IEnumerable<int> ids);
}

public class ContactRepository : Repository<Contact>, IContactRepository
{
    public ContactRepository(TmgWaManagerDbContext db) : base(db)
    {
    }

    public Task<Contact?> GetByPhoneAsync(string phone) =>
        Set.FirstOrDefaultAsync(c => c.PhoneNumber == phone);

    public Task<Contact?> GetWithGroupsAsync(int id) =>
        Set.Include(c => c.GroupMemberships)
            .ThenInclude(m => m.ContactGroup)
            .FirstOrDefaultAsync(c => c.Id == id);

    public Task<List<Contact>> GetEligibleByIdsAsync(IEnumerable<int> ids) =>
        Set.Where(c => ids.Contains(c.Id) && !c.IsOptedOut && c.ConsentStatus == ConsentStatus.Granted)
            .OrderBy(c => c.FullName)
            .ToListAsync();
}

public interface ICampaignRepository : IRepository<Campaign>
{
    Task<Campaign?> GetWithGraphAsync(int id);
    Task<bool> NameExistsAsync(string name, int? excludeId = null);
}

public class CampaignRepository : Repository<Campaign>, ICampaignRepository
{
    public CampaignRepository(TmgWaManagerDbContext db) : base(db)
    {
    }

    public Task<Campaign?> GetWithGraphAsync(int id) =>
        Set.Include(c => c.MessageTemplate)
            .Include(c => c.Recipients)
            .Include(c => c.Activities)
            .FirstOrDefaultAsync(c => c.Id == id);

    public Task<bool> NameExistsAsync(string name, int? excludeId = null) =>
        Set.AnyAsync(c => c.CampaignName == name && (excludeId == null || c.Id != excludeId));
}

public interface ISendingActivityRepository : IRepository<SendingActivity>
{
    Task<List<SendingActivity>> GetRecentByRecipientAsync(int campaignRecipientId, int take);
}

public class SendingActivityRepository : Repository<SendingActivity>, ISendingActivityRepository
{
    public SendingActivityRepository(TmgWaManagerDbContext db) : base(db)
    {
    }

    public Task<List<SendingActivity>> GetRecentByRecipientAsync(int campaignRecipientId, int take) =>
        Set.Where(a => a.CampaignRecipientId == campaignRecipientId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(take)
            .ToListAsync();
}
