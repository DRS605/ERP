import { useEffect, useMemo, useState, type ReactNode } from "react";
import type { PreciosCalculados } from "../lib/calculoPrecios";
import { api } from "../lib/cliente";
import type { Familia } from "../lib/familias";
import { cantidad, eurPrecio, fecha, fechaHora } from "../lib/format";
import { porcentaje, type LecturaTarifa } from "../lib/preciosCompra";
import { enDivisa } from "../lib/proveedoresArticulo";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { AMBITOS, porUnidad, precioEnPalabras, PROCESOS, textoPrecio, type CambioPrecio, type cuerpoPrecios, type LineaPrecios, type Partida, type Tarifa } from "../lib/tarifas";
import { CalcularPreciosVenta } from "./CalcularPreciosVenta";
import { DataTable, useTabla, type Columna } from "./DataTable";
import { DialogoPrecios } from "./DialogoPrecios";
import { ImportarPreciosVenta, type FicheroPreciosVenta } from "./ImportarPreciosVenta";
import { hoyIso } from "../lib/hoy";

const claseDe = (l: LineaPrecios) => (l.ambito === "Articulo" ? "" : l.ambito === "Familia" ? "Familia" : "Todos los artículos");

export type DatosLinea = ReturnType<typeof cuerpoPrecios> & { productoId: string | null; familiaId: string | null };

interface PropsTabla {
  /** En qué están escritos los precios. */
  tarifa: Pick<Tarifa, "divisa" | "preciosConIva"> & { id?: string };
  lineas: LineaPrecios[];
  puedeEditar: boolean;
  /** Pone los precios de un artículo, de una familia o de todos y devuelve cómo quedan. */
  poner: (datos: DatosLinea) => Promise<LineaPrecios | undefined>;
  /** Calcula muchos a la vez; con `previsualizar` solo dice cómo quedan. */
  calcular: (cuerpo: object) => Promise<PreciosCalculados>;
  /** Pone los de un fichero; con `previsualizar` solo dice qué cambia. */
  importar: (fichero: FicheroPreciosVenta) => Promise<LecturaTarifa>;
  /** Se han puesto o quitado precios: hay que volver a leerlos. */
  onGuardado: () => void;
  onAbrirArticulo?: (id: string) => void;
  /** En los precios especiales: sobre qué tarifa se aplica lo que no es un precio fijo. */
  sobre?: { tarifaId: string | null; suma: boolean };
  exportarComo: string;
  vacio: string;
  /** Dónde están, para el botón y el aviso al quitarlos: «la tarifa», «sus precios especiales». */
  donde: string;
  /** Otros controles junto a «Poner precio». */
  children?: ReactNode;
}

/** Los precios de una tarifa o los especiales de un cliente, y el diálogo para ponerlos, cambiarlos y quitarlos. */
export function TablaPrecios({ tarifa, lineas, puedeEditar, poner, calcular, importar, onGuardado, onAbrirArticulo, sobre, exportarComo, vacio, donde, children }: PropsTabla) {
  const partida: Partida = sobre ? "Tarifa" : "Ficha";
  // undefined: cerrado; null: poner un precio nuevo.
  const [abierta, setAbierta] = useState<LineaPrecios | null | undefined>();
  const [enBloque, setEnBloque] = useState<"calcular" | "importar" | null>(null);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [aviso, setAviso] = useState("");
  const [fallo, setFallo] = useState("");
  const hoy = hoyIso();
  useEffect(() => {
    if (puedeEditar) api.get<Familia[]>("/familias").then((f) => setFamilias(Array.isArray(f) ? f : [])).catch(() => setFamilias([]));
  }, [puedeEditar]);

  const columnas: Columna<LineaPrecios>[] = useMemo(() => {
    const vigentes = (l: LineaPrecios) => l.precios.filter((p) => p.vigente);
    const proximo = (l: LineaPrecios) => l.precios.filter((p) => p.desde && p.desde > hoy).map((p) => p.desde!).sort()[0];
    return [
      { clave: "codigo", titulo: "Código", valor: (l) => l.codigo ?? "", render: (l) => <span className="mono celda-precio">{l.codigo}</span> },
      {
        clave: "nombre", titulo: "Para", valor: (l) => (l.ambito === "Todos" ? "Todos los artículos" : l.nombre),
        render: (l) => (
          <>
            {l.ambito === "Todos" ? <strong>Todos los artículos</strong> : l.nombre}
            {l.ambito === "Familia" && <span className="pill info marca-baja">Familia</span>}
            {!l.activo && <span className="pill err marca-baja">De baja</span>}
          </>
        ),
      },
      { clave: "familia", titulo: "Familia", filtro: "opciones", valor: (l) => l.familia ?? claseDe(l), render: (l) => l.familia ?? "" },
      {
        clave: "precio", titulo: "Precio", sinOrden: true, filtro: false, valor: (l) => vigentes(l).map((p) => textoPrecio(p, tarifa.divisa, partida)).join(" / "),
        render: (l) => {
          const v = vigentes(l);
          const siguiente = proximo(l);
          return (
            <div className="celda-precio">
              {v.length > 0 ? textoPrecio(v[0], tarifa.divisa, partida) : "Sin existencias hoy"}
              {v.length > 1 && <span className="dato-menor">{v.length} precios por cantidad</span>}
              {v[0]?.hasta && <span className="dato-menor">Oferta hasta el {fecha(v[0].hasta)}</span>}
              {siguiente && <span className="dato-menor">Modificación: {fecha(siguiente)}</span>}
            </div>
          );
        },
      },
      { clave: "por", titulo: "Por", filtro: "opciones", valor: (l) => (l.ambito === "Articulo" ? porUnidad(l.unidad, l.precioPor) : ""), render: (l) => (l.ambito === "Articulo" ? porUnidad(l.unidad, l.precioPor) : "") },
      { clave: "neto", titulo: "Precio neto", numerica: true, valor: (l) => l.hoy?.neto ?? null, render: (l) => (l.hoy ? enDivisa(l.hoy.neto, tarifa.divisa) : "") },
      {
        clave: "siniva", titulo: "Sin IVA, ud. base", numerica: true, valor: (l) => l.hoy?.sinIva ?? null,
        render: (l) => (l.hoy?.sinIva != null ? <>{eurPrecio(l.hoy.sinIva)}{l.unidadBase && <span className="dato-menor">por {l.unidadBase}</span>}</> : ""),
      },
      { clave: "ficha", titulo: "En su ficha", numerica: true, valor: (l) => l.precioFicha, render: (l) => (l.precioFicha !== null ? eurPrecio(l.precioFicha) : "") },
      {
        clave: "margen", titulo: "Margen %", numerica: true, valor: (l) => l.hoy?.margen ?? null,
        render: (l) => (l.hoy?.margen != null ? <span className={l.hoy.margen < 0 ? "neg" : undefined}>{l.hoy.margen.toLocaleString("es-ES")} %</span> : ""),
      },
    ];
  }, [tarifa.divisa, partida, hoy]);
  const tabla = useTabla(columnas, lineas);
  const hecho = (mensaje: string) => {
    setEnBloque(null);
    setFallo("");
    setAviso(mensaje);
    onGuardado();
  };

  return (
    <>
      {(puedeEditar || children) && (
        <div className="acciones-lista acciones-pestana">
          {puedeEditar && <button type="button" className="btn small" onClick={() => { setAviso(""); setAbierta(null); }}>+ Añadir precio</button>}
          {puedeEditar && <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setEnBloque("calcular"); }}>Calcular precios</button>}
          {puedeEditar && <button type="button" className="btn small secondary" onClick={() => { setAviso(""); setEnBloque("importar"); }}>Importar de Excel</button>}
          {children}
        </div>
      )}
      {aviso && <p className="aviso" role="status">{aviso}</p>}
      {fallo && <p className="ayuda-error" role="alert">{fallo}</p>}
      <DataTable tabla={tabla} nombres={["precio", "precios"]} exportarComo={exportarComo} claveFila={(l) => l.id} onFila={(l) => { setAviso(""); setAbierta(l); }}
        vacio={vacio} />
      <p className="nota-campo" style={{ marginTop: 10 }}>Prioridad: precio del artículo, de su familia y general.</p>
      {enBloque === "calcular" && (
        <CalcularPreciosVenta tarifa={tarifa} lineas={lineas} visibles={tabla.hayFiltros && tabla.visibles.length > 0 ? tabla.visibles : null} familias={familias} tarifaBase={sobre?.tarifaId} partida={partida}
          calcular={calcular} onCerrar={() => setEnBloque(null)} onAplicados={hecho} />
      )}
      {enBloque === "importar" && <ImportarPreciosVenta donde={donde} leer={importar} onCerrar={() => setEnBloque(null)} onAplicados={hecho} />}
      {abierta !== undefined && (
        <DialogoPrecios titulo={abierta ? (abierta.ambito === "Todos" ? "Todos los artículos" : abierta.nombre) : "Asignar precio"} tarifa={tarifa} linea={abierta} familias={familias} soloLectura={!puedeEditar} sobre={sobre} textoQuitar={`Quitar de ${donde}`}
          onCerrar={() => setAbierta(undefined)}
          onAbrirArticulo={abierta?.productoId && onAbrirArticulo ? () => onAbrirArticulo(abierta.productoId!) : undefined}
          onGuardar={async (datos) => {
            const quedo = await poner(datos);
            setAbierta(undefined);
            setAviso(quedo ? `Precio guardado: ${quedo.ambito === "Todos" ? "todos los artículos" : quedo.nombre}.` : "Precio guardado.");
            onGuardado();
          }}
          onQuitar={abierta ? () => {
            const quien = abierta.ambito === "Todos" ? "El precio de todos" : abierta.nombre;
            setAbierta(undefined);
            api.del(`/tarifas/precios/${abierta.id}`).then(() => { setFallo(""); setAviso(`${quien} eliminado de ${donde}.`); onGuardado(); }).catch((e: Error) => setFallo(e.message));
          } : undefined} />
      )}
    </>
  );
}

const POR_PAGINA = 200;

/** Los cambios de precio de una tarifa o de unos precios especiales: cuándo, quién, lo que había y lo que quedó. */
export function HistoricoPrecios({ tarifa, partida = "Ficha", exportarComo, informe }: { tarifa: Pick<Tarifa, "id" | "divisa">; partida?: Partida; exportarComo: string; /** De qué es en el informe de cambios: «tarifa=…». */ informe: string }) {
  const ir = useIr();
  const [filtro, setFiltro] = useState({ desde: "", hasta: "" });
  const [limite, setLimite] = useState(POR_PAGINA);
  const [datos, setDatos] = useState<{ total: number; cambios: CambioPrecio[] } | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    const q = new URLSearchParams({ limite: String(limite) });
    if (filtro.desde) q.set("desde", filtro.desde);
    if (filtro.hasta) q.set("hasta", filtro.hasta);
    api.get<{ total: number; cambios: CambioPrecio[] }>(`/tarifas/${tarifa.id}/historico?${q}`)
      .then((h) => { if (vigente) { setDatos(h ?? { total: 0, cambios: [] }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [tarifa.id, filtro, limite]);

  const enPalabras = (p: CambioPrecio["anterior"]) => precioEnPalabras(p, tarifa.divisa, partida);
  const columnas: Columna<CambioPrecio>[] = [
    { clave: "cuando", titulo: "Fecha", valor: (c) => c.registradoEn, render: (c) => fechaHora(c.registradoEn) },
    { clave: "usuario", titulo: "Usuario", filtro: "opciones", valor: (c) => c.usuario ?? "", render: (c) => c.usuario ?? "" },
    { clave: "nombre", titulo: "Para", valor: (c) => (c.ambito === "Todos" ? "Todos los artículos" : c.nombre), render: (c) => <>{c.codigo && <span className="mono">{c.codigo} </span>}{c.ambito === "Todos" ? "Todos los artículos" : c.nombre}{c.ambito === "Familia" && <span className="dato-menor">{AMBITOS.Familia}</span>}</> },
    {
      clave: "vale", titulo: "Vigencia", filtro: false, valor: (c) => c.desde ?? "",
      render: (c) => <>{c.desde ? `Desde ${fecha(c.desde)}` : "Siempre"}{c.hasta && ` hasta ${fecha(c.hasta)}`}{c.cantidadDesde > 0 && <span className="dato-menor">A partir de {cantidad(c.cantidadDesde)}</span>}</>,
    },
    { clave: "antes", titulo: "Precio anterior", filtro: false, valor: (c) => enPalabras(c.anterior), render: (c) => enPalabras(c.anterior) || "Sin precio" },
    { clave: "ahora", titulo: "Precio nuevo", filtro: false, valor: (c) => enPalabras(c.nuevo), render: (c) => enPalabras(c.nuevo) || "Quitado" },
    { clave: "variacion", titulo: "Variación", numerica: true, filtro: false, valor: (c) => c.variacion ?? 0, render: (c) => (c.variacion ? porcentaje(c.variacion) : "") },
    { clave: "proceso", titulo: "Reposición", filtro: "opciones", valor: (c) => PROCESOS[c.proceso], render: (c) => <>{PROCESOS[c.proceso]}{c.detalle && <span className="dato-menor">{c.detalle}</span>}</> },
  ];

  return (
    <>
      <div className="acciones-lista acciones-pestana">
        <label className="fecha-filtro">Desde <input type="date" value={filtro.desde} onChange={(e) => setFiltro((f) => ({ ...f, desde: e.target.value }))} /></label>
        <label className="fecha-filtro">Hasta <input type="date" value={filtro.hasta} onChange={(e) => setFiltro((f) => ({ ...f, hasta: e.target.value }))} /></label>
        {ir && sesion.tienePermiso("informe.leer") && <button type="button" className="btn small secondary" onClick={() => ir(`/cambios-precio?${informe}`)}>Informe de cambios</button>}
      </div>
      {error && <p className="ayuda-error" role="alert">{error}</p>}
      {!datos && !error && <p className="vacio-ficha">Cargando…</p>}
      {datos && (
        <DataTable columnas={columnas} filas={datos.cambios} nombres={["cambio", "cambios"]} exportarComo={exportarComo}
          claveFila={(c) => `${c.registradoEn}|${c.ambito}|${c.codigo ?? c.nombre}|${c.desde ?? ""}|${c.cantidadDesde}`} vacio="No hay cambios de precio en esas fechas." />
      )}
      {datos && datos.total > datos.cambios.length && (
        <p className="nota-campo" style={{ marginTop: 10 }}>
          Mostrando los {datos.cambios.length} últimos de {datos.total}. <button type="button" className="btn small secondary" onClick={() => setLimite((l) => l + POR_PAGINA)}>Ver más</button>
        </p>
      )}
    </>
  );
}
