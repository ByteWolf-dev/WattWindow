# API image: build with the SDK, run on the smaller ASP.NET runtime as a non-root user.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Core/Core.csproj Core/
COPY Domain/Domain.csproj Domain/
COPY Web/Web.csproj Web/
RUN dotnet restore Web/Web.csproj
COPY Core/ Core/
COPY Domain/ Domain/
COPY Web/ Web/
RUN dotnet publish Web/Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Web.dll"]
