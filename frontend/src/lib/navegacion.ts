// Mapa de la interfaz por áreas (estilo B «Puesto de mando»): el carril oscuro muestra las áreas y el submenú
// las pantallas del área en grupos (Documentos, Maestros, Análisis…). Una pantalla puede estar en varias áreas
// (Clientes en Ventas y en Maestros): se queda el área que la persona eligió si la contiene.

export interface EntradaMenu {
  a: string;
  etiqueta: string;
}

export interface GrupoMenu {
  titulo: string;
  entradas: EntradaMenu[];
}

export interface Area {
  clave: string;
  etiqueta: string;
  /** Rótulo del carril, cuando el nombre no cabe en 72 px. */
  corta?: string;
  grupos: GrupoMenu[];
  /** Va abajo del todo en el carril (Ajustes). */
  alPie?: boolean;
}

const e = (a: string, etiqueta: string): EntradaMenu => ({ a, etiqueta });

export const AREAS: Area[] = [
  {
    clave: "inicio",
    etiqueta: "Inicio",
    grupos: [{ titulo: "Mi día", entradas: [e("/inicio", "Panel"), e("/avisos", "Avisos"), e("/aprobaciones", "Aprobaciones")] }],
  },
  {
    clave: "ventas",
    etiqueta: "Ventas",
    grupos: [
      {
        titulo: "Documentos",
        entradas: [
          e("/presupuestos", "Presupuestos"),
          e("/pedidos-venta", "Pedidos de venta"),
          e("/entregas-bloque", "Entregar pedidos en bloque"),
          e("/albaranes", "Albaranes"),
          e("/facturas", "Facturas"),
          e("/facturacion-bloque", "Facturar en bloque"),
          e("/facturas-recurrentes", "Facturación periódica"),
          e("/tpv", "Puesto de venta (TPV)"),
          e("/devoluciones", "Devoluciones"),
          e("/reclamaciones", "Reclamaciones"),
          e("/cartas-porte", "Cartas de porte"),
        ],
      },
      {
        titulo: "Maestros",
        entradas: [
          e("/clientes", "Clientes"),
          e("/tarifas", "Tarifas"),
          e("/cargos-abonos", "Conceptos adicionales"),
          e("/motivos-incidencia", "Motivos de devolución y reclamación"),
          e("/comerciales", "Comerciales"),
          e("/zonas-reparto", "Zonas de reparto"),
          e("/transportistas", "Transportistas"),
        ],
      },
      {
        titulo: "Análisis",
        entradas: [
          e("/documentos-pendientes", "Documentos pendientes"),
          e("/analisis-ventas", "Análisis de ventas"),
          e("/listado-terceros?clase=Clientes", "Listado de clientes"),
          e("/riesgo-clientes", "Riesgo de clientes"),
          e("/resumen-reclamaciones", "Resumen de reclamaciones"),
          e("/precios-venta", "Precios de venta"),
          e("/cambios-precio", "Cambios de precio"),
          e("/margenes", "Márgenes"),
          e("/comisiones", "Comisiones"),
          e("/cargos-acreedor", "Conceptos por acreedor"),
          e("/objetivos-venta", "Objetivos de venta"),
        ],
      },
    ],
  },
  {
    clave: "compras",
    etiqueta: "Compras",
    grupos: [
      {
        titulo: "Documentos",
        entradas: [
          e("/solicitudes-compra", "Solicitudes de compra"),
          e("/peticiones-oferta", "Peticiones de oferta"),
          e("/pedidos-compra", "Pedidos de compra"),
          e("/albaranes-compra", "Albaranes de compra"),
          e("/devoluciones-compra", "Devoluciones"),
          e("/recepcion", "Buzón de facturas"),
          e("/facturas-compra", "Facturas de compra"),
          e("/importaciones", "Importaciones"),
        ],
      },
      { titulo: "Maestros", entradas: [e("/proveedores", "Proveedores"), e("/acreedores", "Acreedores"), e("/agricultores", "Agricultores"), e("/conceptos-compra", "Conceptos adicionales")] },
      { titulo: "Planificación", entradas: [e("/reposicion", "Reposición")] },
      { titulo: "Análisis", entradas: [e("/pendientes-compra", "Documentos pendientes"), e("/analisis-compras", "Análisis de compras"), e("/precios-compra", "Precios de compra"), e("/listado-terceros?clase=Proveedores", "Listado de proveedores"), e("/cargos-acreedor", "Conceptos por acreedor")] },
    ],
  },
  {
    clave: "almacen",
    etiqueta: "Almacén",
    grupos: [
      { titulo: "Existencias", entradas: [e("/stock", "Stock"), e("/reservas", "Reservas"), e("/lotes", "Lotes"), e("/caducidades", "Caducidades"), e("/reposicion", "Reposición"), e("/niveles-stock", "Niveles de stock")] },
      { titulo: "Movimientos", entradas: [e("/documentos-almacen", "Entradas y salidas"), e("/traspasos", "Traspasos"), e("/recuentos", "Recuentos"), e("/movimientos-almacen", "Todos los movimientos")] },
      { titulo: "Análisis", entradas: [e("/valoracion-existencias", "Valoración"), e("/entradas-salidas", "Entradas y salidas por periodo"), e("/rotacion-existencias", "Rotación")] },
      {
        titulo: "Maestros",
        entradas: [e("/productos", "Artículos"), e("/familias", "Familias"), e("/caracteristicas", "Características"), e("/codigos-barras", "Códigos de barras"), e("/almacenes", "Almacenes"), e("/motivos-almacen", "Motivos de almacén")],
      },
      { titulo: "Producción", entradas: [e("/produccion", "Producción"), e("/agro", "Agro y trazabilidad")] },
    ],
  },
  {
    clave: "tesoreria",
    etiqueta: "Tesorería",
    grupos: [
      { titulo: "Cartera", entradas: [e("/cobros", "Cobros"), e("/pagos", "Pagos"), e("/remesas", "Remesas de adeudos"), e("/remesas-pago", "Remesas de pago"), e("/efectos", "Pagarés y cheques")] },
      { titulo: "Mostrador", entradas: [e("/cierres-caja", "Cierres de caja"), e("/cajas", "Cajas")] },
      { titulo: "Bancos", entradas: [e("/cuentas-bancarias", "Cuentas bancarias"), e("/movimientos-tesoreria", "Movimientos de tesorería"), e("/conciliacion", "Conciliación"), e("/financiacion", "Financiación")] },
      { titulo: "Análisis", entradas: [e("/prevision-tesoreria", "Previsión de tesorería"), e("/riesgo-clientes", "Riesgo de clientes"), e("/diferencias-cambio", "Diferencias de cambio")] },
    ],
  },
  {
    clave: "contabilidad",
    etiqueta: "Contabilidad",
    corta: "Contab.",
    grupos: [
      { titulo: "Contabilidad", entradas: [e("/contabilidad", "Diario y plan de cuentas"), e("/inmovilizado", "Inmovilizado")] },
      { titulo: "Analítica", entradas: [e("/centros-coste", "Centros de coste"), e("/analisis", "Análisis por centro"), e("/proyectos", "Proyectos")] },
      { titulo: "Grupo", entradas: [e("/consolidacion", "Consolidación de grupo")] },
    ],
  },
  {
    clave: "impuestos",
    etiqueta: "Impuestos",
    grupos: [
      { titulo: "Configuración", entradas: [e("/tipos-iva", "Tipos de IVA"), e("/series", "Series y numeración"), e("/cierre-periodos", "Cierre de periodos")] },
      { titulo: "Registros de facturación", entradas: [e("/verifactu", "VERI*FACTU")] },
      { titulo: "Modelos", entradas: [e("/informes?categoria=fiscal", "Modelos oficiales"), e("/iva-impagados", "IVA de impagados"), e("/impuesto-plastico", "Envases de plástico (592)")] },
    ],
  },
  {
    clave: "informes",
    etiqueta: "Informes",
    grupos: [
      { titulo: "Informes", entradas: [e("/informes", "Catálogo de informes")] },
      { titulo: "Terceros", entradas: [e("/listado-terceros", "Listado de terceros"), e("/riesgo-clientes", "Riesgo de clientes")] },
    ],
  },
  {
    clave: "maestros",
    etiqueta: "Maestros",
    grupos: [
      {
        titulo: "Terceros",
        entradas: [
          e("/clientes", "Clientes"),
          e("/proveedores", "Proveedores"),
          e("/acreedores", "Acreedores"),
          e("/agricultores", "Agricultores"),
          e("/comerciales", "Comerciales"),
          e("/transportistas", "Transportistas"),
          e("/zonas-reparto", "Zonas de reparto"),
          e("/tipos-tercero", "Tipos de cliente/proveedor"),
          e("/personal", "Personal"),
        ],
      },
      { titulo: "Cobros y pagos", entradas: [e("/formas-pago", "Formas de pago"), e("/entidades-bancarias", "Entidades bancarias"), e("/divisas", "Divisas")] },
      { titulo: "Artículos", entradas: [e("/productos", "Artículos"), e("/familias", "Familias"), e("/marcas", "Marcas"), e("/fabricantes", "Fabricantes"), e("/codigos-mercancia", "Códigos de mercancía"), e("/mercancias-peligrosas", "Mercancías peligrosas"), e("/unidades-medida", "Unidades de medida"), e("/tarifas", "Tarifas"), e("/importar-articulos", "Importar artículos")] },
    ],
  },
  {
    clave: "ajustes",
    etiqueta: "Ajustes",
    alPie: true,
    grupos: [
      { titulo: "Empresa", entradas: [e("/empresa", "Datos de la empresa"), e("/parametros", "Parámetros"), e("/modulos", "Módulos"), e("/series", "Series y numeración"), e("/disenos-impresos", "Diseño de impresos"), e("/cierre-periodos", "Cierre de periodos"), e("/reglas-aprobacion", "Reglas de aprobación")] },
      { titulo: "Personas", entradas: [e("/usuarios", "Usuarios"), e("/roles", "Roles"), e("/actividades", "Actividades")] },
      {
        titulo: "Sistema",
        entradas: [
          e("/personalizacion", "Campos personalizados"),
          e("/integraciones", "Integraciones"),
          e("/auditoria", "Auditoría"),
          e("/implantacion", "Implantación"),
        ],
      },
    ],
  },
];

/** Primer tramo de la ruta («/clientes/c1?x» → «/clientes»). */
export const baseDeRuta = (ruta: string) => "/" + (ruta.split("?")[0].split("/")[1] ?? "");

/** Todas las pantallas, sin repetir, con el área en la que aparecen primero. */
export const PANTALLAS: (EntradaMenu & { area: string })[] = (() => {
  const vistas = new Map<string, EntradaMenu & { area: string }>();
  for (const area of AREAS) {
    for (const g of area.grupos) {
      for (const x of g.entradas) {
        if (!vistas.has(x.a)) vistas.set(x.a, { ...x, area: area.etiqueta });
      }
    }
  }
  return [...vistas.values()];
})();

/** Áreas que contienen la pantalla de una ruta. */
export function areasDeRuta(ruta: string): Area[] {
  const base = baseDeRuta(ruta);
  const con = (es: (a: string) => boolean) => AREAS.filter((a) => a.grupos.some((g) => g.entradas.some((x) => es(x.a))));
  // Primero la que la tiene tal cual: «/informes» está en Informes, y «/informes?categoria=fiscal», en Impuestos.
  return [...new Set([...con((a) => a === ruta), ...con((a) => baseDeRuta(a) === base)])];
}

/** Nombre de la pantalla de una ruta, para la pestaña de trabajo. */
export function nombreDePantalla(ruta: string): string {
  const exacta = PANTALLAS.find((p) => p.a === ruta);
  if (exacta) return exacta.etiqueta;
  const base = baseDeRuta(ruta);
  return PANTALLAS.find((p) => baseDeRuta(p.a) === base && !p.a.includes("?"))?.etiqueta ?? PANTALLAS.find((p) => baseDeRuta(p.a) === base)?.etiqueta ?? "Core Evolution";
}

/** Compara sin mayúsculas ni tildes. */
export const normalizar = (s: string) =>
  s
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase();
