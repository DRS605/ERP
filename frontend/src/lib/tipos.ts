/** Tipos de datos que devuelve la API de Core Evolution (los usados por la SPA). */

export interface Usuario {
  id: string;
  nombre: string;
  email?: string;
}

export interface Empresa {
  id: string;
  nif: string;
  razonSocial: string;
  rolCodigo?: string;
}

export interface LoginRespuesta {
  token: string;
  usuario: Usuario;
  requiere2fa?: boolean;
}

export interface SeleccionRespuesta {
  token: string;
}

/** Ficha de cliente (GET /clientes/{id}). La razón social y el NIF son de su sujeto (comunes a sus fichas). */
export interface Cliente {
  id: string;
  /** Razón social (o nombre y apellidos): común a todas las fichas del mismo NIF. */
  nombre: string;
  /** Nombre con el que se conoce esta ficha (plataforma, tienda…). */
  nombreComercial?: string | null;
  codigo?: string | null;
  nifFiscal?: string | null;
  nifIva?: string | null;
  email?: string | null;
  calle?: string;
  codigoPostal?: string;
  poblacion: string;
  provincia: string;
  pais?: string;
  activo: boolean;
  porcentajeIrpfDefecto: number;
  /** Comerciante minorista en recargo de equivalencia: sus facturas lo llevan siempre. */
  recargoEquivalencia?: boolean;
  iban?: string | null;
  mandatoReferencia?: string | null;
  mandatoFecha?: string | null;
  tipo?: string | null;
  formaPagoDefectoId?: string | null;
  limiteRiesgo?: number | null;
  esAdministracionPublica?: boolean;
  dir3OficinaContable?: string | null;
  dir3OrganoGestor?: string | null;
  dir3UnidadTramitadora?: string | null;
  actividadNegocioId?: string | null;
  comercialId?: string | null;
  tarifaId?: string | null;
  zonaRepartoId?: string | null;
  transportistaHabitualId?: string | null;
  sujetoId?: string | null;
  creadoEn?: string | null;
  actualizadoEn?: string | null;
}

/** Ficha de proveedor o acreedor (GET /proveedores/{id}). */
export interface Proveedor {
  id: string;
  nombre: string;
  nombreComercial?: string | null;
  codigo: string | null;
  nifFiscal: string | null;
  nifIva?: string | null;
  email: string | null;
  calle?: string;
  codigoPostal?: string;
  poblacion: string;
  provincia: string;
  pais?: string;
  porcentajeIrpfDefecto: number;
  claveRetencion: string | null;
  activo: boolean;
  esAcreedor: boolean;
  formaPago?: string;
  formaPagoDefectoId?: string | null;
  limiteRiesgo?: number | null;
  iban?: string | null;
  tipo?: string | null;
  actividadNegocioId?: string | null;
  sujetoId?: string | null;
  creadoEn?: string | null;
  actualizadoEn?: string | null;
}

/** Elemento de un maestro auxiliar para los desplegables de las fichas (comercial, tarifa, zona…). */
export interface Opcion {
  id: string;
  nombre: string;
  codigo?: string | null;
  activo?: boolean;
  activa?: boolean;
  ambito?: string;
}

/** Actividad de negocio (clasificación transversal compartida por el grupo). */
export interface Actividad {
  id: string;
  nombre: string;
  activa: boolean;
}

export interface FacturaResumen {
  id: string;
  numeroCompleto: string;
  fechaEmision: string;
  fechaVencimiento: string;
  clienteNombre: string;
  clienteNif?: string | null;
  baseImponible: number;
  cuotaIva: number;
  retencionIrpf: number;
  total: number;
  estado: string;
  tipo: string;
}
