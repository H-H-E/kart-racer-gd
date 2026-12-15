import {dotnet} from './_framework/dotnet.js'
const runtime = await dotnet.create()
export const forces = (await runtime.getAssemblyExports('TaxiCore.dll')).Program
