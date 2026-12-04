using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Application.Contracts;
using NoName_Hotel.Application.DTO.CountryDto;
using NoName_Hotel.Common.Results;
using NoName_Hotel.Common.Constants;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Common.QuerableXtensions.Filtering;
using NoName_Hotel.Common.QuerableXtensions.Paging;
using NoName_Hotel.Application.DTO.HotelDto;
using NoName_Hotel.Application.Querying;
using Microsoft.AspNetCore.JsonPatch;
using NoName_Hotel.Application.Validation;

namespace NoName_Hotel.Application.Services
{
    public class CountriesService(IHotelRepository context, IMapper mapper) : ICountriesService
    {
        public async Task<Result<IEnumerable<GetCountriesDto>>> GetCountriesAsync(CountryFilterParameters countryFilterParameters)
        {
            var query = context.Query<Country>().AsQueryable();
            if (!string.IsNullOrWhiteSpace(countryFilterParameters.Search))
            {
                var term = countryFilterParameters.Search.Trim();

                query = query.Where(a => EF.Functions.Like(a.Name, $"%{term}%") ||
                        EF.Functions.Like(a.ShortName, $"%{term}%"));
            }
            var countries = await query
                .AsNoTracking()
                .ProjectTo<GetCountriesDto>(mapper.ConfigurationProvider)
                .ToListAsync();

            return Result<IEnumerable<GetCountriesDto>>.Success(countries);
        }

        public async Task<Result<GetCountryDto>> GetCountryAsync(int id)
        {
            var country = await context.Query<Country>()
                .AsNoTracking()
                .Where(q => q.CountryId == id)
                .ProjectTo<GetCountryDto>(mapper.ConfigurationProvider)
                .FirstOrDefaultAsync();

            return country is null
                ? Result<GetCountryDto>.Failure(new Error(ErrorCodes.NotFound, $"Country '{id}' was not found."))
                : Result<GetCountryDto>.Success(country);
        }

        public async Task<Result<GetCountryDto>> CreateCountryAsync(CreateCountryDto createDto)
        {
            try
            {
                var exists = await CountryExistsAsync(createDto.Name);
                if (exists)
                {
                    return Result<GetCountryDto>.Failure(new Error(ErrorCodes.Conflict, $"Country with name '{createDto.Name}' already exists."));
                }

                var country = mapper.Map<Country>(createDto);
                context.Add(country);
                await context.SaveChangesAsync();

                var dto = mapper.Map<GetCountryDto>(country);

                return Result<GetCountryDto>.Success(dto);
            }
            catch
            {
                return Result<GetCountryDto>.Failure(new Error(ErrorCodes.Failure, "An unexpected error occurred while creating the country."));
            }
        }

        public async Task<Result> UpdateCountryAsync(int id, UpdateCountryDto updateDto)
        {
            try
            {
                if (id != updateDto.Id)
                {
                    return Result.BadRequest(new Error(ErrorCodes.Validation, "Id route value does not match payload Id."));
                }

                var country = await context.Query<Country>()
                    .AsTracking()
                    .FirstOrDefaultAsync(c => c.CountryId == id);
                if (country is null)
                {
                    return Result.NotFound(new Error(ErrorCodes.NotFound, $"Country '{id}' was not found."));
                }

                // Use AutoMapper to map incoming DTO onto the tracked entity
                mapper.Map(updateDto, country);
                await context.SaveChangesAsync();

                return Result.Success();
            }
            catch
            {
                return Result.Failure(new Error(ErrorCodes.Failure, "An unexpected error occurred while updating the country."));
            }
        }

        public async Task<Result> DeleteCountryAsync(int id)
        {
            try
            {
                var country = await context.Query<Country>()
                    .AsTracking()
                    .FirstOrDefaultAsync(c => c.CountryId == id);
                if (country is null)
                {
                    return Result.NotFound(new Error(ErrorCodes.NotFound, $"Country '{id}' was not found."));
                }

                var branchIds = context.Query<Hotel>().Where(h => h.CountryId == id).Select(h => h.Id);
                if (await context.Query<NoName_Hotel.Domain.Finance.FinancialAuditEvent>().AnyAsync(a => branchIds.Contains(a.HotelId))
                    || await context.Query<Booking>().AnyAsync(b => branchIds.Contains(b.HotelId)))
                    return Result.Failure(new Error(ErrorCodes.Conflict, "A country with reservation or retained financial history cannot be deleted. Deactivate its branches instead."));
                context.Remove(country);
                await context.SaveChangesAsync();

                return Result.Success();
            }
            catch
            {
                return Result.Failure(new Error(ErrorCodes.Failure, "An unexpected error occurred while deleting the country."));
            }
        }

        public async Task<bool> CountryExistsAsync(int id)
        {
            return await context.Query<Country>().AsNoTracking().AnyAsync(e => e.CountryId == id);
        }

        public async Task<bool> CountryExistsAsync(string name)
        {
            return await context.Query<Country>()
                .AsNoTracking()
                .AnyAsync(c => c.Name.ToLower().Trim() == name.ToLower().Trim());
        }

        public async Task<Result<GetCountryHotelsDto>> GetCountryHotelsAsync(int countryId, PaginationParameters paginationParameters, CountryFilterParameters countryFilterParameters)
        {
            var exist = await CountryExistsAsync(countryId);

            if (!exist)
            {
                return Result<GetCountryHotelsDto>.Failure(
                    new Error(ErrorCodes.NotFound, $"Country '{countryId}' was not found"));
            }

            var countryName = await context.Query<Country>()
                .Where(a => a.CountryId == countryId)
                .Select(a => a.Name)
                .SingleAsync();

            var HotelsQuery = context.Query<Hotel>()
                .Where(a => a.CountryId == countryId && a.IsActive)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(countryFilterParameters.Search))
            {
                var terms = countryFilterParameters.Search.Trim();

                HotelsQuery = HotelsQuery.Where(a => EF.Functions.Like(a.Name, $"%{terms}%"));
            }

            HotelsQuery = (countryFilterParameters.SortBy?.Trim().ToLowerInvariant()) switch
            {
                "name" => countryFilterParameters.SortDescending ?
                        HotelsQuery.OrderByDescending(h => h.Name) :
                        HotelsQuery.OrderBy(h => h.Name),
                "rating" => countryFilterParameters.SortDescending ?
                        HotelsQuery.OrderByDescending(h => h.Rating) :
                        HotelsQuery.OrderBy(h => h.Rating),
                _ => HotelsQuery.OrderBy(h => h.Name)
            };

            var pageHotel = await HotelsQuery
                      .ProjectTo<GetHotelSlimDto>(mapper.ConfigurationProvider)
                      .ToPageResultAsync(paginationParameters);

            var result = new GetCountryHotelsDto
            {
                Id = countryId,
                Name = countryName,
                Hotels = pageHotel
            };

            return Result<GetCountryHotelsDto>.Success(result);

        }

        public async Task<Result> PatchCountryAsycn(int Id, JsonPatchDocument<UpdateCountryDto> patcDoc)
        {
            if (patcDoc.Operations.Count > 20 || patcDoc.Operations.Any(op =>
                (op.path != "/name" && op.path != "/shortName") ||
                (op.op != "add" && op.op != "replace" && op.op != "remove" && op.op != "test")))
                return Result.BadRequest(new Error(ErrorCodes.Validation, "Only name and shortName may be patched, using at most 20 supported operations."));
            var country = await context.Query<Country>()
                .AsTracking()
                .FirstOrDefaultAsync(c => c.CountryId == Id);

            if(country is null)
            {
                return Result.BadRequest(new Error(ErrorCodes.NotFound, $"country '{Id}' was not found"));
            }

            var countryDto = mapper.Map<UpdateCountryDto>(country);
            var patchErrors = new List<Error>();
            patcDoc.ApplyTo(countryDto, error => patchErrors.Add(new Error(ErrorCodes.Validation, error.ErrorMessage)));
            if (patchErrors.Count > 0) return Result.BadRequest(patchErrors.ToArray());
            var validation = DtoValidation.Errors(countryDto);
            if (validation.Length > 0) return Result.BadRequest(validation);


            if(countryDto.Id != Id)
            {
               return Result.BadRequest(new Error(ErrorCodes.Validation, "cannot modify the Id field"));
            }

            var normalized = countryDto.Name.ToLower().Trim();
            var duplicates = await context.Query<Country>()
                .AnyAsync(a => a.Name.ToLower().Trim() == normalized &&
                     a.CountryId != Id);
            if (duplicates)
            {
                return Result.Failure(new Error(ErrorCodes.Conflict, $"country with name '{countryDto.Name}' already exist"));
            }

            mapper.Map(countryDto, country);

            await context.SaveChangesAsync();

            return Result.Success();
        }
    }
}
