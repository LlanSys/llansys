// LlanSys on Azure Container Apps (consumption plan): one container app for the website, one manual job that
// applies database migrations, PostgreSQL Flexible Server (Burstable B1ms), a storage account for uploaded images,
// optional Azure Communication Services email, and Log Analytics.
//
//   az group create -n rg-llansys-production -l southafricanorth
//   az deployment group create -g rg-llansys-production -f main.bicep -p @production.parameters.json
//
// Providers stay switchable: anything in appSettings / appSecrets overrides the defaults below, e.g. use Resend
// instead of ACS, or Hetzner Object Storage instead of Azure Blob, by setting Email__* / Media__* there.

targetScope = 'resourceGroup'

@description('Short name used in resource names, e.g. llansys.')
param prefix string = 'llansys'

@allowed(['production', 'staging'])
param environmentName string = 'production'

param location string = resourceGroup().location

@description('Full image references, e.g. ghcr.io/llansys/llansys-web:sha-1a2b3c4.')
param webImage string
param migrateImage string

@description('Container registry. Leave registryUsername empty if the images are public.')
param registryServer string = 'ghcr.io'
param registryUsername string = ''
@secure()
param registryPassword string = ''

@description('Public site address, e.g. https://llansys.com (used for links, sitemap and share images).')
param publicOrigin string

@secure()
param postgresAdminPassword string

@description('Create Azure Communication Services email with a free Azure-managed sending domain.')
param deployEmail bool = true

@description('Plain (non-secret) environment variables for the web app, e.g. {"Captcha__Provider":"Turnstile"}.')
param appSettings object = {}

@description('Secret environment variables for the web app, e.g. {"Captcha__SecretKey":"…","Platform__IpHashPepper":"…"}.')
@secure()
param appSecrets object = {}

var name = '${prefix}-${environmentName}'
var compactName = toLower(replace('${prefix}${environmentName}', '-', ''))
var hasRegistryCredentials = !empty(registryUsername)

// ---------- Logs ----------
resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-${name}'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

// ---------- Database ----------
resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: 'psql-${name}'
  location: location
  sku: { name: 'Standard_B1ms', tier: 'Burstable' }
  properties: {
    version: '17'
    administratorLogin: 'llansys'
    administratorLoginPassword: postgresAdminPassword
    storage: { storageSizeGB: 32, autoGrow: 'Enabled' }
    backup: { backupRetentionDays: 14, geoRedundantBackup: 'Disabled' }
    highAvailability: { mode: 'Disabled' }
    network: { publicNetworkAccess: 'Enabled' }
  }

  resource database 'databases' = {
    name: 'llansys'
  }

  // Allows Azure services (the container app and migration job) to connect. Access still needs the password.
  resource allowAzure 'firewallRules' = {
    name: 'AllowAzureServices'
    properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
  }
}

var connectionString = 'Host=${postgres.properties.fullyQualifiedDomainName};Database=llansys;Username=llansys;Password=${postgresAdminPassword};SSL Mode=Require'

// ---------- Uploaded images ----------
resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: take('st${compactName}${uniqueString(resourceGroup().id)}', 24)
  location: location
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' }
  properties: {
    allowBlobPublicAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }

  resource blobs 'blobServices' = {
    name: 'default'

    resource media 'containers' = {
      name: 'media'
      properties: { publicAccess: 'None' }
    }
  }
}

// ---------- Email (optional) ----------
resource emailService 'Microsoft.Communication/emailServices@2023-04-01' = if (deployEmail) {
  name: 'email-${name}'
  location: 'global'
  properties: { dataLocation: 'Europe' }

  resource managedDomain 'domains' = {
    name: 'AzureManagedDomain'
    location: 'global'
    properties: { domainManagement: 'AzureManaged', userEngagementTracking: 'Disabled' }
  }
}

resource communication 'Microsoft.Communication/communicationServices@2023-04-01' = if (deployEmail) {
  name: 'acs-${name}'
  location: 'global'
  properties: {
    dataLocation: 'Europe'
    linkedDomains: [emailService::managedDomain.id]
  }
}

var emailFromAddress = deployEmail ? 'DoNotReply@${emailService::managedDomain!.properties.mailFromSenderDomain}' : ''

// ---------- Container Apps ----------
resource containerEnv 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: 'cae-${name}'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

var registries = hasRegistryCredentials ? [
  { server: registryServer, username: registryUsername, passwordSecretRef: 'registry-password' }
] : []

var baseSecrets = concat(
  [{ name: 'db-connection', value: connectionString }],
  hasRegistryCredentials ? [{ name: 'registry-password', value: registryPassword }] : [],
  deployEmail ? [{ name: 'acs-connection', value: communication!.listKeys().primaryConnectionString }] : [])

var appSecretEntries = [for item in items(appSecrets): {
  name: toLower(replace(replace(item.key, '__', '-'), '_', '-'))
  value: item.value
}]

// Settings known before deployment (loopable). appSettings entries override these.
var defaultSettings = union({
  ASPNETCORE_ENVIRONMENT: 'Production'
  PublicSite__PublicOrigin: publicOrigin
  DataProtection__Store: 'Database'
  ReverseProxy__Enabled: 'true'
  // The app is only reachable through the Container Apps ingress, which sets X-Forwarded-For.
  ReverseProxy__TrustAllProxies: 'true'
  Media__Provider: 'AzureBlob'
  Media__AzureBlob__Container: 'media'
  Media__CleanupEnabled: 'true'
}, deployEmail ? { Email__Provider: 'AzureCommunication' } : {}, appSettings)

// Settings only known during deployment; skipped when appSettings supplies its own value.
var runtimeSettings = concat(
  contains(appSettings, 'Media__AzureBlob__AccountUrl') ? [] : [{ name: 'Media__AzureBlob__AccountUrl', value: storage.properties.primaryEndpoints.blob }],
  deployEmail && !contains(appSettings, 'Email__FromAddress') ? [{ name: 'Email__FromAddress', value: emailFromAddress }] : [])

var envFromSettings = [for item in items(defaultSettings): { name: item.key, value: string(item.value) }]
var envFromSecrets = [for item in items(appSecrets): {
  name: item.key
  secretRef: toLower(replace(replace(item.key, '__', '-'), '_', '-'))
}]
var envCommon = concat(
  [{ name: 'ConnectionStrings__Default', secretRef: 'db-connection' }],
  deployEmail ? [{ name: 'Email__AzureCommunication__ConnectionString', secretRef: 'acs-connection' }] : [])

resource web 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'ca-${name}-web'
  location: location
  identity: { type: 'SystemAssigned' }
  properties: {
    managedEnvironmentId: containerEnv.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
        allowInsecure: false
        // Interactive Server pages keep a live connection; keep each visitor on the same replica.
        stickySessions: { affinity: 'sticky' }
      }
      registries: registries
      secrets: concat(baseSecrets, appSecretEntries)
    }
    template: {
      containers: [
        {
          name: 'web'
          image: webImage
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: concat(envCommon, runtimeSettings, envFromSettings, envFromSecrets)
          probes: [
            { type: 'Liveness', httpGet: { path: '/health/live', port: 8080 }, periodSeconds: 30 }
            { type: 'Readiness', httpGet: { path: '/health/ready', port: 8080 }, periodSeconds: 15 }
          ]
        }
      ]
      scale: { minReplicas: 1, maxReplicas: 2 }
    }
  }
}

resource migrate 'Microsoft.App/jobs@2024-03-01' = {
  name: 'caj-${name}-migrate'
  location: location
  properties: {
    environmentId: containerEnv.id
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 900
      replicaRetryLimit: 0
      manualTriggerConfig: { parallelism: 1, replicaCompletionCount: 1 }
      registries: registries
      secrets: concat(
        [{ name: 'db-connection', value: connectionString }],
        hasRegistryCredentials ? [{ name: 'registry-password', value: registryPassword }] : [])
    }
    template: {
      containers: [
        {
          name: 'migrate'
          image: migrateImage
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [{ name: 'ConnectionStrings__Default', secretRef: 'db-connection' }]
        }
      ]
    }
  }
}

// The web app reads and writes images with its own identity (no storage keys in settings).
resource blobContributor 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, web.id, 'blob-data-contributor')
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'ba92f5b4-2d11-453d-a403-e96b0029c9fe')
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

output webUrl string = 'https://${web.properties.configuration.ingress.fqdn}'
output webAppName string = web.name
output migrateJobName string = migrate.name
output emailFromAddress string = emailFromAddress
