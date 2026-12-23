// Las declaraciones del impuesto sobre los envases de plástico: modelo 592 (quien fabrica y quien compra en la UE) y A22 (devolución).
import { eur, fecha } from "./format";
import { regimenesDe, type ClavePlastico, type RegimenPlastico } from "./plastico";

export type ActividadPlastico = "Fabricante" | "Adquirente" | "Devolucion";
export type DestinoPlastico = "Ingresar" | "SinCuota" | "Compensar" | "Devolver";
export type ConceptoPlastico = "ExistenciaInicial" | "Fabricacion" | "Devolucion" | "Entrega" | "Baja" | "Adquisicion" | "EnvioFuera" | "Destruccion" | "Solicitud" | "EntregaNoHecha" | "VueltaAlAlmacen";
export type OrigenPlastico = "Apunte" | "Factura" | "AlbaranVenta" | "AlbaranCompra" | "Almacen";

/** Un asiento del libro de un periodo. */
export interface AsientoPlastico {
  /** Correlativo en el periodo; cero en lo que no va al libro. */
  numero: number;
  concepto: ConceptoPlastico;
  clave: ClavePlastico;
  productoId: string | null;
  articulo: string;
  fecha: string;
  justificante: string;
  kg: number;
  kgNoReciclado: number;
  regimen: RegimenPlastico;
  tercero: string | null;
  nif: string | null;
  deduce: boolean;
  motivo: string | null;
  origen: OrigenPlastico;
  documentoId: string | null;
  apunteId: string | null;
}

export interface CasillasPlastico { kg: number; kgNoReciclado: number; tipo: number; cuota: number; deduccion: number; compensacion: number; resultado: number }

/** Lo que debería quedar de un artículo según el libro y lo que hay en el almacén. */
export interface CuadrePlastico {
  productoId: string;
  articulo: string;
  clave: ClavePlastico;
  regimen: RegimenPlastico;
  inicial: number;
  fabricado: number;
  entregado: number;
  bajas: number;
  queda: number;
  almacen: number;
  diferencia: number;
  diferenciaNoReciclado: number;
}

/** Plástico que una factura rectificativa quita de la que corrige: hay que decir qué pasó con él. */
export interface RectificacionPlastico {
  documentoId: string;
  documento: string;
  fecha: string;
  corrige: string;
  productoId: string;
  articulo: string;
  clave: ClavePlastico;
  kg: number;
  kgNoReciclado: number;
  tercero: string | null;
  nif: string | null;
}

/** Una venta fuera de España de algo comprado aquí: se puede pedir la devolución de lo que se pagó. */
export interface OperacionPlastico extends Omit<RectificacionPlastico, "corrige"> { origen: OrigenPlastico }

export interface CompensacionPlastico { liquidacionId: string; periodo: string; importe: number }
export interface LineaAsientoPlastico { cuenta: string; nombre: string; debe: number; haber: number; concepto: string | null }

export interface LiquidacionPlastico extends CasillasPlastico {
  id: string;
  actividad: ActividadPlastico;
  ejercicio: number;
  periodo: string;
  desde: string;
  hasta: string;
  cip: string;
  fecha: string;
  destino: DestinoPlastico;
  justificante: string | null;
  nrc: string | null;
  iban: string | null;
  estado: "Presentada" | "Anulada";
  asientoNumero: number | null;
  fechaPago: string | null;
  pagoNumero: number | null;
  aFavor: number;
  caduca: string | null;
  compensaciones: CompensacionPlastico[];
}

/** Un periodo de una declaración: casillas, libro y lo que hay que mirar antes de presentarla. */
export interface PeriodoPlastico {
  actividad: ActividadPlastico;
  ejercicio: number;
  periodo: string;
  mensual: boolean;
  desde: string;
  hasta: string;
  finPlazo: string;
  finDomiciliacion: string | null;
  finPlazoLibro: string | null;
  cip: string | null;
  casillas: CasillasPlastico;
  destinos: DestinoPlastico[];
  compensaciones: CompensacionPlastico[];
  aFavor: number;
  libro: AsientoPlastico[];
  sinEfecto: AsientoPlastico[];
  cuadre: CuadrePlastico[];
  porRevisar: RectificacionPlastico[];
  propuestas: OperacionPlastico[];
  avisos: string[];
  presentada: LiquidacionPlastico | null;
  cambios: string | null;
  impedimento: string | null;
  asiento: { lineas: LineaAsientoPlastico[]; impedimento: string | null; enFacturas: number | null } | null;
}

export interface DatosEmpresaPlastico {
  cipFabricante: string | null;
  cipAdquirente: string | null;
  mensual: boolean;
  contactoNombre: string | null;
  contactoTelefono: string | null;
  contactoEmail: string | null;
  oficinaFabricante?: string | null;
  oficinaAdquirente?: string | null;
}

/** Lo que se apunta a mano en el libro. */
export interface DatosApunte {
  actividad: ActividadPlastico;
  concepto: ConceptoPlastico;
  fecha: string;
  clave: ClavePlastico;
  productoId: string | null;
  articulo: string;
  kg: number;
  kgNoReciclado: number;
  regimen: RegimenPlastico;
  justificante: string;
  tercero: string | null;
  nif: string | null;
  documentoId: string | null;
  motivo: string | null;
}

export const ACTIVIDADES: { valor: ActividadPlastico; nombre: string; modelo: string; libro: string }[] = [
  { valor: "Fabricante", nombre: "Fabricante", modelo: "Modelo 592 · Fabricante", libro: "Contabilidad de productos" },
  { valor: "Adquirente", nombre: "Compras en la UE", modelo: "Modelo 592 · Compras en la UE", libro: "Libro registro de existencias" },
  { valor: "Devolucion", nombre: "Devolución", modelo: "Modelo A22 · Devolución", libro: "Lo que se pide" },
];
export const actividadDe = (valor: ActividadPlastico) => ACTIVIDADES.find((a) => a.valor === valor) ?? ACTIVIDADES[0];
export const esActividad = (texto: string | null): texto is ActividadPlastico => ACTIVIDADES.some((a) => a.valor === texto);

export const CONCEPTOS: Record<ConceptoPlastico, string> = {
  ExistenciaInicial: "Existencia inicial",
  Fabricacion: "Fabricación",
  Devolucion: "Devolución para destruir o reciclar",
  Entrega: "Entrega",
  Baja: "Baja sin entregar",
  Adquisicion: "Compra en la UE",
  EnvioFuera: "Envío fuera de España",
  Destruccion: "Destrucción",
  Solicitud: "Devolución que se pide",
  EntregaNoHecha: "Entrega que no se hizo",
  VueltaAlAlmacen: "Vuelta al almacén",
};

/** Los que se pueden apuntar a mano en cada declaración. */
export const CONCEPTOS_A_MANO: Record<ActividadPlastico, ConceptoPlastico[]> = {
  Fabricante: ["Baja", "Fabricacion", "Entrega", "Devolucion", "ExistenciaInicial"],
  Adquirente: ["Adquisicion", "EnvioFuera", "Destruccion", "Devolucion"],
  Devolucion: ["Solicitud"],
};

/** Lo que se decide sobre lo que quita una rectificativa. */
export const DECISIONES: { concepto: ConceptoPlastico; nombre: string; efecto: string }[] = [
  { concepto: "Devolucion", nombre: "Lo devolvió para destruirlo o reciclarlo", efecto: "Se deduce de la cuota." },
  { concepto: "EntregaNoHecha", nombre: "No se llegó a entregar", efecto: "Se quita de las entregas." },
  { concepto: "VueltaAlAlmacen", nombre: "Volvió al almacén para venderlo", efecto: "No cambia la cuota." },
];

const REGIMENES: Record<RegimenPlastico, string> = {
  Sujeto: "Tributa",
  PinturasYAdhesivos: "Pinturas y adhesivos",
  NoSeEntregaConMercancia: "No se entrega con la mercancía",
  Sanitario: "Uso sanitario",
  Ensilado: "Ensilado",
  OtroDestino: "No se usa en envases",
  EnviadoFuera: "Enviado fuera de España",
  PerdidoAntesDeEntregar: "Perdido antes de entregarlo",
  TraidoConSanitarios: "Llegó con medicamentos dentro",
  ReenviadoFuera: "Reenviado fuera en plazo",
  DestruidoEnPlazo: "Destruido en plazo",
  HastaCincoKilos: "No pasa de 5 kg al mes",
};
export const nombreRegimen = (r: RegimenPlastico) => REGIMENES[r] ?? r;

/** Cómo puede tributar lo que se apunta: depende del concepto y de la clase de producto. */
export function regimenesDelApunte(concepto: ConceptoPlastico, clave: ClavePlastico): RegimenPlastico[] {
  const deFicha = regimenesDe(clave).map((r) => r.valor);
  switch (concepto) {
    case "Baja": return ["PerdidoAntesDeEntregar"];
    case "Entrega": return [...deFicha, "EnviadoFuera"];
    case "Adquisicion": return [...deFicha, "TraidoConSanitarios"];
    case "ExistenciaInicial":
    case "Fabricacion": return deFicha;
    default: return ["Sujeto"];
  }
}

/** Las letras del artículo 81.1 de la Ley 7/2022. */
export const MOTIVOS_DEVOLUCION: { valor: string; nombre: string; sinEnvase?: boolean }[] = [
  { valor: "d", nombre: "Comprado en España y enviado fuera" },
  { valor: "a", nombre: "Importado y enviado fuera de España" },
  { valor: "b", nombre: "Importado y estropeado o destruido" },
  { valor: "c", nombre: "Importado y devuelto para destruirlo o volver a fabricar con él" },
  { valor: "e", nombre: "Comprado en España y destinado a medicamentos o productos sanitarios" },
  { valor: "f", nombre: "Comprado en España y modificado para que se pueda reutilizar" },
  { valor: "g", nombre: "Semielaborado o cierre comprado en España que no se usa en envases", sinEnvase: true },
];

/** Quién es el tercero de un apunte. */
export const terceroDe = (concepto: ConceptoPlastico): string | null =>
  concepto === "Adquisicion" ? "Proveedor"
    : concepto === "Entrega" || concepto === "EntregaNoHecha" || concepto === "VueltaAlAlmacen" ? "Cliente"
      : concepto === "EnvioFuera" || concepto === "Solicitud" ? "Destinatario"
        : concepto === "Devolucion" ? "Quien lo devuelve o a quien se devuelve"
          : null;

export const kilos = (n: number) => `${n.toLocaleString("es-ES", { minimumFractionDigits: 3, maximumFractionDigits: 3 })} kg`;
const kg = (n: number) => n.toLocaleString("es-ES", { minimumFractionDigits: 3, maximumFractionDigits: 3 });

export const nombrePeriodo = (periodo: string, ejercicio: number) =>
  `${periodo.endsWith("T") ? `${periodo[0]}.º trimestre` : (MESES[Number(periodo) - 1] ?? periodo)} de ${ejercicio}`;
const MESES = ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"];

/** Los periodos de un año: trimestres o, si la empresa declara cada mes, meses. */
export const periodosDe = (mensual: boolean): { valor: string; nombre: string }[] =>
  mensual ? MESES.map((nombre, i) => ({ valor: String(i + 1), nombre })) : [1, 2, 3, 4].map((n) => ({ valor: `${n}T`, nombre: `${n}.º trimestre` }));

/** El impuesto empezó en 2023. */
export const ejerciciosHasta = (anio: number) => Array.from({ length: Math.max(1, anio - 2022) }, (_, i) => anio - i);

export const DESTINOS: Record<DestinoPlastico, string> = { Ingresar: "A ingresar", SinCuota: "Sin cuota", Compensar: "A compensar más adelante", Devolver: "Pedir la devolución" };

/** Las casillas como se leen en el modelo, con su número. */
export function filasCasillas({ actividad, casillas: c, libro }: Pick<PeriodoPlastico, "actividad" | "casillas" | "libro">): { casilla: string; nombre: string; valor: string; fuerte?: boolean }[] {
  if (actividad === "Devolucion") return [
    { casilla: "", nombre: "Plástico no reciclado por el que se pide", valor: kilos(suma(libro, "kgNoReciclado")) },
    { casilla: "", nombre: "Euros por kilo", valor: eur(c.tipo) },
    { casilla: "", nombre: "A devolver", valor: eur(-c.resultado), fuerte: true },
  ];
  return [
    { casilla: "2", nombre: "Kilos de plástico", valor: kilos(c.kg) },
    { casilla: "3", nombre: "No reciclados (base)", valor: kilos(c.kgNoReciclado) },
    { casilla: "4", nombre: "Euros por kilo", valor: eur(c.tipo) },
    { casilla: "5", nombre: "Cuota íntegra", valor: eur(c.cuota) },
    { casilla: "6", nombre: "Deducciones", valor: eur(c.deduccion) },
    { casilla: "7", nombre: "A compensar de periodos anteriores", valor: eur(c.compensacion) },
    { casilla: "8", nombre: "Resultado", valor: eur(c.resultado), fuerte: true },
  ];
}
const redondearKg = (n: number) => Math.round(n * 1000) / 1000;

/** Qué se hace con el resultado de una declaración presentada, en palabras. */
export const resultadoEnPalabras = (l: Pick<LiquidacionPlastico, "destino" | "resultado">) =>
  l.destino === "Ingresar" ? `${eur(l.resultado)} a ingresar` : l.destino === "SinCuota" ? "Sin cuota" : l.destino === "Compensar" ? `${eur(-l.resultado)} a compensar` : `${eur(-l.resultado)} a devolver`;

/** El libro para imprimirlo (POST /informes/pdf): con sus columnas y sus sumas. */
export function libroImpreso(p: PeriodoPlastico) {
  const a = actividadDe(p.actividad);
  const conMotivo = p.actividad === "Devolucion";
  return {
    titulo: `${a.libro} · ${nombrePeriodo(p.periodo, p.ejercicio)}`,
    subtitulo: [a.modelo, p.cip && `CIP ${p.cip}`, `Del ${fecha(p.desde)} al ${fecha(p.hasta)}`].filter(Boolean).join(" · "),
    columnas: [
      { titulo: "N.º", numerica: true }, { titulo: "Fecha", numerica: false }, { titulo: conMotivo ? "Motivo" : "Concepto", numerica: false }, { titulo: "Producto", numerica: false },
      { titulo: "Justificante", numerica: false }, { titulo: "Kg", numerica: true }, { titulo: "No reciclados", numerica: true }, { titulo: "Tributación", numerica: false }, { titulo: "Tercero", numerica: false },
    ],
    filas: p.libro.map((x) => [
      String(x.numero), fecha(x.fecha), conMotivo ? motivoDe(x.motivo) : CONCEPTOS[x.concepto], x.articulo, x.justificante, kg(x.kg), kg(x.kgNoReciclado), x.deduce && !conMotivo ? "Deduce" : nombreRegimen(x.regimen),
      [x.tercero, x.nif].filter(Boolean).join(" · "),
    ]),
    totales: ["", "", "", conMotivo ? "Total" : `Resultado: ${eur(p.casillas.resultado)}`, "", ...(conMotivo ? [kg(suma(p.libro, "kg")), kg(suma(p.libro, "kgNoReciclado"))] : ["", ""]), "", ""],
  };
}
const suma = (libro: AsientoPlastico[], campo: "kg" | "kgNoReciclado") => libro.reduce((s, a) => s + a[campo], 0);
export const motivoDe = (letra: string | null) => MOTIVOS_DEVOLUCION.find((m) => m.valor === letra)?.nombre ?? "";

/** Los kilos de unas unidades de un artículo, según su ficha. */
export function kilosDe(plastico: { kg: number; kgReciclado: number; certificado: string | null }, unidades: number) {
  const reciclado = plastico.certificado ? plastico.kgReciclado : 0;
  return { kg: redondearKg(plastico.kg * unidades), kgNoReciclado: redondearKg((plastico.kg - reciclado) * unidades) };
}

/** El apunte que iguala el libro con el almacén: baja si falta, fabricación sin apuntar si sobra. */
export function apunteDeCuadre(c: CuadrePlastico, p: Pick<PeriodoPlastico, "hasta">, hoy: string): Partial<DatosApunte> {
  const falta = c.diferencia < 0;
  return {
    concepto: falta ? "Baja" : "Fabricacion", regimen: falta ? "PerdidoAntesDeEntregar" : c.regimen, clave: c.clave, productoId: c.productoId, articulo: c.articulo,
    kg: Math.abs(c.diferencia), kgNoReciclado: Math.abs(redondearKg(c.diferenciaNoReciclado)), fecha: p.hasta < hoy ? p.hasta : hoy,
  };
}
