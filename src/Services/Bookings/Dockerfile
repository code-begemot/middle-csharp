FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy the project files first so the restore layer is reused while only code changes.
COPY src/Shared/MiddleCsharp.Contracts/MiddleCsharp.Contracts.csproj src/Shared/MiddleCsharp.Contracts/
COPY src/Shared/MiddleCsharp.Observability/MiddleCsharp.Observability.csproj src/Shared/MiddleCsharp.Observability/
COPY src/Services/Bookings/MiddleCsharp.Bookings.Domain/MiddleCsharp.Bookings.Domain.csproj src/Services/Bookings/MiddleCsharp.Bookings.Domain/
COPY src/Services/Bookings/MiddleCsharp.Bookings.Application/MiddleCsharp.Bookings.Application.csproj src/Services/Bookings/MiddleCsharp.Bookings.Application/
COPY src/Services/Bookings/MiddleCsharp.Bookings.Infrastructure/MiddleCsharp.Bookings.Infrastructure.csproj src/Services/Bookings/MiddleCsharp.Bookings.Infrastructure/
COPY src/Services/Bookings/MiddleCsharp.Bookings.Presentation/MiddleCsharp.Bookings.Presentation.csproj src/Services/Bookings/MiddleCsharp.Bookings.Presentation/
RUN dotnet restore "src/Services/Bookings/MiddleCsharp.Bookings.Presentation/MiddleCsharp.Bookings.Presentation.csproj"

COPY src/ src/
RUN dotnet publish "src/Services/Bookings/MiddleCsharp.Bookings.Presentation/MiddleCsharp.Bookings.Presentation.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MiddleCsharp.Bookings.Presentation.dll"]
