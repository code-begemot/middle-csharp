FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy the project files first so the restore layer is reused while only code changes.
COPY src/Shared/MiddleCsharp.Contracts/MiddleCsharp.Contracts.csproj src/Shared/MiddleCsharp.Contracts/
COPY src/Shared/MiddleCsharp.Observability/MiddleCsharp.Observability.csproj src/Shared/MiddleCsharp.Observability/
COPY src/Services/Events/MiddleCsharp.Events.Domain/MiddleCsharp.Events.Domain.csproj src/Services/Events/MiddleCsharp.Events.Domain/
COPY src/Services/Events/MiddleCsharp.Events.Application/MiddleCsharp.Events.Application.csproj src/Services/Events/MiddleCsharp.Events.Application/
COPY src/Services/Events/MiddleCsharp.Events.Infrastructure/MiddleCsharp.Events.Infrastructure.csproj src/Services/Events/MiddleCsharp.Events.Infrastructure/
COPY src/Services/Events/MiddleCsharp.Events.Presentation/MiddleCsharp.Events.Presentation.csproj src/Services/Events/MiddleCsharp.Events.Presentation/
RUN dotnet restore "src/Services/Events/MiddleCsharp.Events.Presentation/MiddleCsharp.Events.Presentation.csproj"

COPY src/ src/
RUN dotnet publish "src/Services/Events/MiddleCsharp.Events.Presentation/MiddleCsharp.Events.Presentation.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MiddleCsharp.Events.Presentation.dll"]
