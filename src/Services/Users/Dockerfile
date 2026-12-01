FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy the project files first so the restore layer is reused while only code changes.
COPY src/Shared/MiddleCsharp.Observability/MiddleCsharp.Observability.csproj src/Shared/MiddleCsharp.Observability/
COPY src/Services/Users/MiddleCsharp.Users.Domain/MiddleCsharp.Users.Domain.csproj src/Services/Users/MiddleCsharp.Users.Domain/
COPY src/Services/Users/MiddleCsharp.Users.Application/MiddleCsharp.Users.Application.csproj src/Services/Users/MiddleCsharp.Users.Application/
COPY src/Services/Users/MiddleCsharp.Users.Infrastructure/MiddleCsharp.Users.Infrastructure.csproj src/Services/Users/MiddleCsharp.Users.Infrastructure/
COPY src/Services/Users/MiddleCsharp.Users.Presentation/MiddleCsharp.Users.Presentation.csproj src/Services/Users/MiddleCsharp.Users.Presentation/
RUN dotnet restore "src/Services/Users/MiddleCsharp.Users.Presentation/MiddleCsharp.Users.Presentation.csproj"

COPY src/ src/
RUN dotnet publish "src/Services/Users/MiddleCsharp.Users.Presentation/MiddleCsharp.Users.Presentation.csproj" -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MiddleCsharp.Users.Presentation.dll"]
