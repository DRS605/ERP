/** Tipos de datos que devuelve la API de Core Evolution (los usados por la SPA). */
import type { AgrupacionAlbaran, AgrupacionFactura, PeriodicidadFactura } from "./facturacionBloque";
import type { RegimenPlastico } from "./plastico";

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
  /** Zona horaria (nombre IANA), la del domicilio. */
  zona?: string;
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
  /** Cuándo se dio de baja (null si está de alta). */
  fechaBaja?: string | null;
  /** Cliente potencial: se le hacen presupuestos, pero no pedidos, albaranes ni facturas. */
  esPotencial?: boolean;
  /** Notas internas de la ficha (no salen en documentos). */
  observaciones?: string | null;
  /** Texto que se propone en las observaciones de sus pedidos y facturas. */
  observacionesDocumentos?: string | null;
  /** % de descuento por pronto pago que se aplica por defecto en sus facturas. */
  descuentoProntoPago?: number;
  /** Condición de portes habitual. */
  portes?: CondicionPortes;
  /** Incoterm 2020 habitual (EXW, FCA, FOB…). */
  incoterm?: string | null;
  /** Sus albaranes se imprimen y se le envían con precios. */
  albaranValorado?: boolean;
  /** Qué entregas van en la misma factura y cada cuánto se le factura. */
  agrupacionFactura?: AgrupacionFactura;
  agrupacionAlbaran?: AgrupacionAlbaran;
  periodicidadFactura?: PeriodicidadFactura;
  /** Régimen de IVA de sus ventas: fuera del general fija el IVA de las líneas sujetas. */
  regimenIva?: RegimenIvaCliente;
  /** Sus facturas no entran en el modelo 347. */
  excluirModelo347?: boolean;
  /** Pide que la factura diga el impuesto del plástico ya pagado por los envases comprados. */
  informarPlastico?: boolean;
  /** Por lo que hace con los envases, los que fabrica la empresa no llevan el impuesto; con la fecha de su declaración. */
  exencionPlastico?: RegimenPlastico | null;
  declaracionPlastico?: string | null;
  /** Lo que se le vende se factura a otro cliente, que es quien lo paga. */
  facturarAId?: string | null;
  facturarANombre?: string | null;
  /** No es empresa ni profesional: cambia cuándo se recupera el IVA de lo que no paga. */
  esParticular?: boolean;
  /** Vinculado a la empresa: el IVA de lo que no paga no se recupera. */
  esVinculado?: boolean;
  /** Su concurso de acreedores, si lo ha habido. */
  concurso?: ConcursoCliente | null;
  /** En la que se le hacen los documentos. Null: en euros. */
  divisa?: string | null;
  /** En el que se le hacen los documentos y los correos. Null: en español. */
  idioma?: string | null;
}

/** Por qué se ha concluido un concurso. Con las tres primeras hay que volver a repercutirle el IVA que se recuperó. */
export type ConclusionConcurso = "Revocado" | "Pagado" | "Desistimiento" | "Otra";
export interface ConcursoCliente {
  /** La del auto que lo declara y la del día en que se publicó en el BOE, desde la que corre el plazo. */
  fechaAuto: string;
  fechaPublicacion: string;
  juzgado?: string | null;
  procedimiento?: string | null;
  administrador?: string | null;
  administradorEmail?: string | null;
  fechaConclusion?: string | null;
  conclusion?: ConclusionConcurso | null;
}

/** Régimen de IVA del cliente (mismos valores que RegimenIvaCliente del servidor). */
export type RegimenIvaCliente = "General" | "Intracomunitario" | "Exportacion" | "Exento" | "InversionSujetoPasivo";

/** Quién paga el transporte en los documentos de venta. */
export type CondicionPortes = "NoAplica" | "Pagados" | "Debidos";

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
  /** Qué presta, si es acreedor (servicios, profesional, arrendador…). */
  tipoAcreedor?: TipoAcreedor | null;
  formaPago?: string;
  formaPagoDefectoId?: string | null;
  limiteRiesgo?: number | null;
  iban?: string | null;
  tipo?: string | null;
  actividadNegocioId?: string | null;
  sujetoId?: string | null;
  creadoEn?: string | null;
  actualizadoEn?: string | null;
  /** Cuándo se dio de baja (null si está de alta). */
  fechaBaja?: string | null;
  /** % de descuento por pronto pago que nos concede. */
  descuentoProntoPago?: number;
  /** Quién paga el transporte de sus envíos. */
  portes?: CondicionPortes;
  /** Incoterm 2020 habitual de sus envíos. */
  incoterm?: string | null;
  transportistaHabitualId?: string | null;
  /** Días que tarda en servir desde el pedido. */
  plazoEntregaDias?: number | null;
  /** Importe mínimo que admite por pedido, en su divisa (null = sin mínimo). */
  pedidoMinimo?: number | null;
  /** En la que factura (null = euros). */
  divisa?: string | null;
  /** El de los documentos que se le envían (null = español). */
  idioma?: string | null;
  /** Texto que se propone en las observaciones de los pedidos que se le hacen. */
  observacionesDocumentos?: string | null;
  /** Notas internas de la ficha. */
  observaciones?: string | null;
  /** Régimen de IVA de sus facturas: fuera del general fija el IVA que se propone en sus gastos. */
  regimenIva?: RegimenIvaProveedor;
  /** Tipo de IVA que se propone en sus gastos (null = el de su régimen o el general de la empresa). */
  codigoIvaDefecto?: string | null;
  /** Acogido al régimen especial del criterio de caja (clave 07 en el SII). */
  criterioCaja?: boolean;
  /** Sus facturas no entran en el modelo 347. */
  excluirModelo347?: boolean;
  /** Agricultor al que se le compra con esta ficha: su régimen, IVA y retención se llevan desde el agricultor. */
  agricultorId?: string | null;
  agricultorNombre?: string | null;
  /** Agricultor en régimen general con acuerdo de autofacturación: desde cuándo la empresa le expide las facturas. */
  autofacturacionDesde?: string | null;
}

/** Tipo de acreedor (mismos valores que TipoAcreedor del servidor). */
export type TipoAcreedor =
  | "Servicios"
  | "Profesional"
  | "Arrendador"
  | "Suministros"
  | "Transportista"
  | "Comisionista"
  | "Aseguradora"
  | "Financiera"
  | "Administracion";

/** Un tipo de acreedor y su propuesta fiscal (GET /proveedores/tipos-acreedor). */
export interface DescripcionTipoAcreedor {
  tipo: TipoAcreedor;
  nombre: string;
  descripcion: string;
  /** Cuenta de gasto del PGC donde suele ir lo que se le paga (623, 621…). */
  cuentaGasto: string;
  regimenIva: RegimenIvaProveedor;
  codigoIvaDefecto: string | null;
  /** Retención a persona física o entidad en atribución de rentas. */
  irpfPersonaFisica: number;
  /** Retención a una sociedad. */
  irpfEntidad: number;
  claveRetencion: string | null;
}

/** Régimen de IVA de las compras a un proveedor (mismos valores que RegimenIvaProveedor del servidor). */
export type RegimenIvaProveedor = "General" | "Intracomunitario" | "Importacion" | "Exento" | "InversionSujetoPasivo" | "Agricultura";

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
  /** El número de pedido del cliente o la referencia, si es de toda la factura. */
  referencia?: string | null;
  /** Los números de los pedidos y de los albaranes de los que sale. */
  pedidos?: string[];
  albaranes?: string[];
}

/** Cómo está el riesgo de un cliente frente a su límite. */
export type EstadoRiesgo = "SinLimite" | "Holgado" | "CercaDelLimite" | "Superado";

/** Aval o garantía que respalda el crédito de un cliente. */
export interface AvalCliente {
  id: string;
  entidad: string;
  importe: number;
  referencia: string | null;
  fechaInicio: string | null;
  fechaVencimiento: string | null;
  notas: string | null;
  /** Cubre hoy (entre su inicio y su vencimiento). */
  vigente: boolean;
}

/** Un cambio del límite de riesgo (null = sin límite). */
export interface CambioLimiteRiesgo {
  fecha: string;
  anterior: number | null;
  nuevo: number | null;
  motivo: string | null;
  usuario: string | null;
}

export interface FacturaRiesgo {
  id: string;
  numero: string;
  tipo: string;
  fechaEmision: string;
  proximoVencimiento: string | null;
  total: number;
  pendiente: number;
  vencido: number;
  diasVencido: number;
}

export interface PartidaRiesgo {
  id: string;
  referencia: string | null;
  fechaEmision: string;
  vencimiento: string;
  pendiente: number;
  vencida: boolean;
}

export interface PedidoRiesgo {
  /** Null: es un albarán que no sale de ningún pedido. */
  pedidoId: string | null;
  albaranId?: string | null;
  numeroCompleto: string;
  fecha: string;
  estado: string;
  servidoSinFacturar: number;
  sinServir: number;
  /** El cliente que lo recibe, si es otro. */
  entregadoA?: string | null;
}

/** GET /clientes/{id}/riesgo: el riesgo del cliente con su desglose y los documentos que lo forman. */
export interface RiesgoCliente {
  clienteId: string;
  aLaFecha: string;
  limite: number | null;
  avalVigente: number;
  vencido: number;
  porVencer: number;
  abonosPendientes: number;
  carteraInicial: number;
  servidoSinFacturar: number;
  pedidoSinServir: number;
  incluyeServidoSinFacturar: boolean;
  incluyePedidosSinServir: boolean;
  riesgo: number;
  disponible: number | null;
  porcentajeConsumido: number | null;
  descubierto: number;
  estado: EstadoRiesgo;
  facturas: FacturaRiesgo[];
  partidasCartera: PartidaRiesgo[];
  pedidos: PedidoRiesgo[];
  avales: AvalCliente[];
  historial: CambioLimiteRiesgo[];
}

/** Un cliente en GET /clientes/riesgos. */
export interface RiesgoClienteResumen {
  clienteId: string;
  codigo: string | null;
  nombre: string;
  limite: number | null;
  avalVigente: number;
  vencido: number;
  riesgo: number;
  disponible: number | null;
  porcentajeConsumido: number | null;
  descubierto: number;
  estado: EstadoRiesgo;
  /** Desglose (T7e2b): lo que aún no ha vencido, abonos, cartera inicial, lo servido y lo pedido, y los días del vencido más antiguo. */
  porVencer?: number;
  abonosPendientes?: number;
  carteraInicial?: number;
  servidoSinFacturar?: number;
  pedidoSinServir?: number;
  diasVencido?: number;
}

export interface RiesgosClientes {
  aLaFecha: string;
  totalRiesgo: number;
  totalVencido: number;
  superados: number;
  clientes: RiesgoClienteResumen[];
}

/** Ventas de un cliente o compras de un proveedor en el ejercicio (GET /clientes/actividad, /proveedores/actividad). */
export interface ActividadTerceroResumen {
  terceroId: string;
  documentos: number;
  /** Base imponible del ejercicio hasta hoy (o hasta el 31/12 si es un ejercicio pasado). */
  base: number;
  total: number;
  /** Base del ejercicio anterior hasta el mismo día. */
  baseAnteriorMismoPeriodo: number;
  /** Base de todo el ejercicio anterior. */
  baseAnterior: number;
  ultimoDocumento: string | null;
}

export interface ActividadTerceros {
  lado: "Clientes" | "Proveedores";
  ejercicio: number;
  hasta: string;
  base: number;
  baseAnteriorMismoPeriodo: number;
  baseAnterior: number;
  /** Solo los que tienen movimiento en el ejercicio o en el anterior, de más a menos. */
  terceros: ActividadTerceroResumen[];
}

/** Factura emitida o recibida de la vista rápida (las anuladas salen con pendiente 0). */
export interface DocumentoReciente {
  id: string;
  numero: string;
  concepto: string | null;
  fecha: string;
  total: number;
  pendiente: number;
  estado: string;
}

/** Actividad de un tercero (GET /clientes/{id}/actividad, /proveedores/{id}/actividad). */
export interface ActividadTercero {
  lado: "Clientes" | "Proveedores";
  terceroId: string;
  ejercicio: number;
  hasta: string;
  documentos: number;
  base: number;
  total: number;
  baseAnteriorMismoPeriodo: number;
  baseAnterior: number;
  /** % de la base frente al mismo periodo del ejercicio anterior (null si entonces no hubo). */
  variacion: number | null;
  /** Lo que queda por cobrar o pagar de todas sus facturas, de cualquier ejercicio. */
  pendiente: number;
  documentosPendientes: number;
  ultimoDocumento: string | null;
  recientes: DocumentoReciente[];
}

/** Proceso que cubre un bloqueo de tercero: un grupo (ventas, compras, todo) o una operación concreta. */
export type ProcesoBloqueado =
  | "Ventas"
  | "Compras"
  | "Todo"
  | "Presupuestos"
  | "PedidosVenta"
  | "AlbaranesVenta"
  | "FacturasVenta"
  | "Cobros"
  | "PedidosCompra"
  | "RecepcionesCompra"
  | "FacturasCompra"
  | "Pagos";

/** Bloqueo impide la operación; Aviso la deja hacer y avisa de su motivo. */
export type NivelBloqueo = "Bloqueo" | "Aviso";

/** A qué lado del tercero toca: cliente (Venta), proveedor (Compra) o a los dos (Todo). */
export type AmbitoBloqueo = "Venta" | "Compra" | "Todo";

/** Bloqueo o aviso de un tercero en la empresa activa (GET /sujetos/{id}/bloqueos y /sujetos/bloqueos/vigentes). */
export interface BloqueoTercero {
  id: string;
  sujetoId: string;
  proceso: ProcesoBloqueado;
  motivo: string;
  fechaInicio?: string | null;
  fechaFin?: string | null;
  activo: boolean;
  nivel: NivelBloqueo;
  /** Activo y dentro de su vigencia hoy. */
  vigente: boolean;
  ambito: AmbitoBloqueo;
  creadoPor?: string | null;
  creadoEn?: string | null;
  levantadoEn?: string | null;
  levantadoPor?: string | null;
}
