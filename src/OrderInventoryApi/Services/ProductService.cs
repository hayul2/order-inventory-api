using Microsoft.EntityFrameworkCore;
using OrderInventoryApi.Common;
using OrderInventoryApi.Common.Exceptions;
using OrderInventoryApi.Data;
using OrderInventoryApi.Domain.Entities;
using OrderInventoryApi.Dtos.Products;

namespace OrderInventoryApi.Services;

public class ProductService : IProductService
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _timeProvider;

    public ProductService(AppDbContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<ProductResponse>> GetProductsAsync(ProductQueryParameters parameters, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, parameters.Page);
        var pageSize = Math.Clamp(parameters.PageSize, 1, 100);

        var query = _db.Products.AsNoTracking().AsQueryable();

        // 비활성 상품은 관리자가 includeInactive=true를 명시한 경우에만 포함한다.
        if (!(isAdmin && parameters.IncludeInactive))
        {
            query = query.Where(p => p.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(parameters.Search))
        {
            var term = parameters.Search.Trim();
            query = query.Where(p =>
                p.Name.Contains(term) ||
                p.Sku.Contains(term) ||
                (p.Description != null && p.Description.Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(parameters.Category))
        {
            var category = parameters.Category.Trim().ToLower();
            query = query.Where(p => p.Category.ToLower() == category);
        }

        if (parameters.MinPrice.HasValue)
        {
            query = query.Where(p => p.Price >= parameters.MinPrice.Value);
        }

        if (parameters.MaxPrice.HasValue)
        {
            query = query.Where(p => p.Price <= parameters.MaxPrice.Value);
        }

        if (parameters.InStockOnly)
        {
            query = query.Where(p => p.Stock > 0);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        query = (parameters.Sort?.Trim().ToLowerInvariant()) switch
        {
            "name" => query.OrderBy(p => p.Name).ThenBy(p => p.Id),
            "price_asc" => query.OrderBy(p => p.Price).ThenBy(p => p.Id),
            "price_desc" => query.OrderByDescending(p => p.Price).ThenBy(p => p.Id),
            "stock" => query.OrderByDescending(p => p.Stock).ThenBy(p => p.Id),
            _ => query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
        };

        var products = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<ProductResponse>
        {
            Items = products.Select(ProductResponse.From).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    public async Task<ProductResponse> GetByIdAsync(int id, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var product = await _db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (product is null || (!product.IsActive && !isAdmin))
        {
            throw new NotFoundException("PRODUCT_NOT_FOUND", $"상품(ID={id})을 찾을 수 없습니다.");
        }

        return ProductResponse.From(product);
    }

    public async Task<ProductResponse> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default)
    {
        var sku = NormalizeSku(request.Sku);

        if (await _db.Products.AnyAsync(p => p.Sku == sku, cancellationToken))
        {
            throw new ConflictException("SKU_ALREADY_EXISTS", $"이미 등록된 SKU입니다: {sku}");
        }

        var now = _timeProvider.GetUtcNow();
        var product = new Product
        {
            Sku = sku,
            Name = request.Name.Trim(),
            Description = NormalizeDescription(request.Description),
            Category = request.Category.Trim(),
            Price = request.Price,
            Stock = request.Stock,
            IsActive = true,
            Version = 0,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Products.Add(product);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ConcurrencyRetry.IsUniqueConstraintViolation(ex))
        {
            _db.ChangeTracker.Clear();
            throw new ConflictException("SKU_ALREADY_EXISTS", $"이미 등록된 SKU입니다: {sku}");
        }

        return ProductResponse.From(product);
    }

    public async Task<ProductResponse> UpdateAsync(int id, UpdateProductRequest request, CancellationToken cancellationToken = default)
    {
        var sku = NormalizeSku(request.Sku);

        for (var attempt = 0; attempt <= ConcurrencyRetry.MaxRetries; attempt++)
        {
            try
            {
                var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
                    ?? throw new NotFoundException("PRODUCT_NOT_FOUND", $"상품(ID={id})을 찾을 수 없습니다.");

                if (await _db.Products.AnyAsync(p => p.Sku == sku && p.Id != id, cancellationToken))
                {
                    throw new ConflictException("SKU_ALREADY_EXISTS", $"이미 등록된 SKU입니다: {sku}");
                }

                product.Sku = sku;
                product.Name = request.Name.Trim();
                product.Description = NormalizeDescription(request.Description);
                product.Category = request.Category.Trim();
                product.Price = request.Price;
                product.UpdatedAt = _timeProvider.GetUtcNow();

                await _db.SaveChangesAsync(cancellationToken);
                return ProductResponse.From(product);
            }
            catch (DbUpdateConcurrencyException) when (attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsUniqueConstraintViolation(ex))
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("SKU_ALREADY_EXISTS", $"이미 등록된 SKU입니다: {sku}");
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 상품 정보를 먼저 수정했습니다. 다시 시도해 주세요.");
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex) && attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex))
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "동시에 처리 중인 요청이 많습니다. 잠시 후 다시 시도해 주세요.");
            }
        }

        throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 상품 정보를 먼저 수정했습니다. 다시 시도해 주세요.");
    }

    public async Task<ProductResponse> RestockAsync(int id, RestockRequest request, CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; attempt <= ConcurrencyRetry.MaxRetries; attempt++)
        {
            try
            {
                var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
                    ?? throw new NotFoundException("PRODUCT_NOT_FOUND", $"상품(ID={id})을 찾을 수 없습니다.");

                if (product.Stock > int.MaxValue - request.Quantity)
                {
                    throw new BadRequestException("STOCK_OVERFLOW", "재고 수량이 처리 가능한 범위를 초과했습니다.");
                }

                product.Stock += request.Quantity;
                product.UpdatedAt = _timeProvider.GetUtcNow();

                await _db.SaveChangesAsync(cancellationToken);
                return ProductResponse.From(product);
            }
            catch (DbUpdateConcurrencyException) when (attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 재고를 먼저 변경했습니다. 다시 시도해 주세요.");
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex) && attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex))
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "동시에 처리 중인 요청이 많습니다. 잠시 후 다시 시도해 주세요.");
            }
        }

        throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 재고를 먼저 변경했습니다. 다시 시도해 주세요.");
    }

    public async Task DeactivateAsync(int id, CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; attempt <= ConcurrencyRetry.MaxRetries; attempt++)
        {
            try
            {
                var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
                    ?? throw new NotFoundException("PRODUCT_NOT_FOUND", $"상품(ID={id})을 찾을 수 없습니다.");

                if (!product.IsActive)
                {
                    return; // 이미 판매 중지된 상품 — 멱등 처리
                }

                product.IsActive = false;
                product.UpdatedAt = _timeProvider.GetUtcNow();

                await _db.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException) when (attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 상품을 먼저 변경했습니다. 다시 시도해 주세요.");
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex) && attempt < ConcurrencyRetry.MaxRetries)
            {
                _db.ChangeTracker.Clear();
                await ConcurrencyRetry.DelayAsync(attempt, cancellationToken);
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsTransientLock(ex))
            {
                _db.ChangeTracker.Clear();
                throw new ConflictException("CONCURRENCY_CONFLICT", "동시에 처리 중인 요청이 많습니다. 잠시 후 다시 시도해 주세요.");
            }
        }

        throw new ConflictException("CONCURRENCY_CONFLICT", "다른 요청이 상품을 먼저 변경했습니다. 다시 시도해 주세요.");
    }

    private static string NormalizeSku(string sku) => sku.Trim().ToUpperInvariant();

    private static string? NormalizeDescription(string? description)
        => string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}
