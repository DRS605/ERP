import { useCallback, useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { SituacionDeDua } from "../components/DatosDua";
import { DocumentosEnlazados } from "../components/Enlace";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import type { FacturaCompraEnLista, ListaFacturasCompra } from "../lib/facturasCompra";
import { eur, fecha } from "../lib/format";
import { CLASES_DUA, filtrosDeDuas, PAGOS_DUA, SITUACIONES_DUA, type DuaEnLista, type FiltrosDuas, type ListaDuas } from "../lib/importaciones";
import { redondear } from "../lib/redondeo";
import { RutaFicha, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaDua } from "./FichaDua";
import { NuevoDua } from "./NuevoDua";

const anulada = (d: DuaEnLista) => d.situacion === "Anulado";
/** Lo que hay entre las filas, sin repetir. */
const distintos = (valores: (string | null)[]) => [...new Set(valores.filter((v): v is string => !!v))].join(", ");

/** Las declaraciones aduaneras y las facturas de fuera que aún no la tienen. Cada declaración se abre a página completa (/importaciones/{id}). */
export function Importaciones() {
  const toast = useToast();
  const ir = useIr();
  const inicial = useConsulta();
  const [vista, setVista] = useState<"declaraciones" | "pendientes">(() => (inicial.get("vista") === "pendientes" ? "pendientes" : "declaraciones"));
  const [lista, setLista] = useState<ListaDuas | null>(null);
  const [pendientes, setPendientes] = useState<ListaFacturasCompra | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosDuas>(() => filtrosDeDuas(inicial));
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const puede = sesion.tienePermiso("gasto.gestionar");

  const consulta = consultaDe({ ...filtros });
  const deFacturas = consultaDe({ texto: filtros.texto, desde: filtros.desde, hasta: filtros.hasta, sinDua: "true" });
  const cargar = useCallback(() => {
    let vigente = true;
    const falla = (e: Error) => { if (vigente) setError(e.message); };
    api.get<ListaDuas>(`/compras/importaciones${consulta}`).then((l) => { if (vigente) { setLista({ declaraciones: l?.declaraciones ?? [], hayMas: !!l?.hayMas }); setError(""); } }).catch(falla);
    api.get<ListaFacturasCompra>(`/compras/facturas${deFacturas}`).then((l) => { if (vigente) setPendientes({ facturas: l?.facturas ?? [], hayMas: !!l?.hayMas }); }).catch(falla);
    return () => { vigente = false; };
  }, [consulta, deFacturas]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const declaraciones = useMemo(() => lista?.declaraciones ?? [], [lista]);
  const facturas = useMemo(() => pendientes?.facturas ?? [], [pendientes]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && declaraciones, {
    // La ficha la lee entera, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });
  const poner = (cambio: Partial<FiltrosDuas>) => { setFiltros((f) => ({ ...f, ...cambio })); setElegidas(new Set()); };

  const columnas = useMemo<Columna<DuaEnLista>[]>(() => [
    { clave: "admision", titulo: "Admisión", valor: (d) => d.fechaAdmision, render: (d) => fecha(d.fechaAdmision) },
    { clave: "mrn", titulo: "MRN", valor: (d) => d.mrn, render: (d) => <><strong className="mono entero">{d.mrn}</strong><span className="dato-menor">{d.clase === "Importacion" ? "" : `${CLASES_DUA[d.clase].nombre} · `}<span className="mono">{d.numero}</span></span></> },
    { clave: "clase", titulo: "Tipo", soloExportar: true, valor: (d) => CLASES_DUA[d.clase].nombre, render: () => null },
    { clave: "numero", titulo: "Registro", soloExportar: true, valor: (d) => d.numero, render: () => null },
    { clave: "fecha", titulo: "Fecha de registro", soloExportar: true, valor: (d) => d.fecha, render: () => null },
    { clave: "proveedor", titulo: "Proveedor", minimo: 170, valor: (d) => distintos(d.facturas.map((x) => x.proveedor)),
      render: (d) => <>{distintos(d.facturas.map((x) => x.proveedor))}{d.facturas.length > 0 && <span className="dato-menor dos-lineas">{d.facturas.length === 1 ? "Factura" : "Facturas"} {distintos(d.facturas.map((x) => x.numeroProveedor ?? x.numero))}</span>}</> },
    { clave: "aduana", titulo: "Aduana", minimo: 125, filtro: "opciones", valor: (d) => d.aduana ?? "", render: (d) => d.aduana },
    { clave: "representante", titulo: "Representante", minimo: 150, valor: (d) => d.representante ?? "", render: (d) => (d.pago === "Aduana" ? <span className="dato-menor">{PAGOS_DUA.Aduana}</span> : d.representante) },
    {
      clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (d) => SITUACIONES_DUA[d.situacion].nombre,
      render: (d) => <><SituacionDeDua situacion={d.situacion} />{d.liquidaciones.length > 0 && <span onClick={(e) => e.stopPropagation()}><DocumentosEnlazados documentos={d.liquidaciones} base="/facturas-compra" /></span>}</>,
    },
    // Lo anulado no suma.
    { clave: "valor", titulo: "Valor en aduana", numerica: true, soloExportar: true, valor: (d) => (anulada(d) ? 0 : d.valorEnAduana ?? 0), render: () => null },
    { clave: "aranceles", titulo: "Aranceles", numerica: true, valor: (d) => (anulada(d) ? 0 : d.aranceles), suma: (t) => eur(t), render: (d) => (d.aranceles !== 0 ? eur(d.aranceles) : "") },
    { clave: "base", titulo: "Base del IVA", numerica: true, soloExportar: true, valor: (d) => (anulada(d) ? 0 : d.base), render: () => null },
    { clave: "cuota", titulo: "IVA", numerica: true, valor: (d) => (anulada(d) ? 0 : d.cuota), suma: (t) => eur(t), render: (d) => <>{eur(d.cuota)}{d.diferido && <span className="dato-menor">Diferido</span>}</> },
    { clave: "liquidado", titulo: "Total liquidado", numerica: true, valor: (d) => (anulada(d) ? 0 : d.liquidado), suma: (t) => eur(t), render: (d) => (anulada(d) ? <s className="muted">{eur(d.liquidado)}</s> : <strong>{eur(d.liquidado)}</strong>) },
  ], []);
  const tabla = useTabla(columnas, declaraciones);
  const columnasPendientes = useMemo<Columna<FacturaCompraEnLista>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
    return [
      {
        clave: "marca", titulo: "", cabecera: (visibles) => <MarcaFilas claves={visibles.map((f) => f.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Seleccionar todas" />,
        render: (f) => <MarcaFilas claves={[f.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${f.numeroProveedor ?? f.numero}`} />,
      },
      { clave: "fecha", titulo: "Fecha", valor: (f) => f.fechaFactura, render: (f) => fecha(f.fechaFactura) },
      { clave: "numero", titulo: "Factura", valor: (f) => f.numeroProveedor ?? f.numero, render: (f) => <DocumentosEnlazados documentos={[{ id: f.id, numero: f.numeroProveedor ?? f.numero }]} base="/facturas-compra" /> },
      { clave: "registro", titulo: "Registro", valor: (f) => f.numero, render: (f) => <span className="mono entero">{f.numero}</span> },
      { clave: "proveedor", titulo: "Proveedor", minimo: 200, valor: (f) => f.proveedor ?? "", render: (f) => f.proveedor },
      { clave: "documentos", titulo: "Albaranes", valor: (f) => f.documentos.join(", "), render: (f) => <span className="mono">{f.documentos.join(", ")}</span> },
      { clave: "total", titulo: "Importe", numerica: true, valor: (f) => f.total, suma: (t) => eur(t), render: (f) => <>{eur(f.total)}<EnSuMoneda divisa={f.divisa} importe={f.totalDivisa} /></> },
    ];
  }, [elegidas]);
  const tablaPendientes = useTabla(columnasPendientes, facturas);
  const marcadas = facturas.filter((f) => elegidas.has(f.id));
  /** Con las seleccionadas en la dirección: al recargar la página siguen ahí. */
  const registrar = () => {
    const suyas = marcadas.map((f) => f.id).join(",");
    if (ir) ir(`/importaciones/nuevo?facturas=${suyas}`);
    else abrir(null, new URLSearchParams({ facturas: suyas }));
  };
  const hayMas = vista === "pendientes" ? pendientes?.hayMas : lista?.hayMas;

  return (
    <>
      <RutaFicha base="/importaciones" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaDua key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevoDua key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar}
            onHecho={(d) => { toast(d.estado === "PendienteAprobacion" ? `Declaración ${d.numeroCompleto} registrada, pendiente de aprobación.` : `Declaración ${d.numeroCompleto} registrada.`, "ok"); setElegidas(new Set()); cargar(); abrir({ id: d.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Importaciones</h1>
            <div className="acciones-lista">{puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva declaración</button>}</div>
          </div>
          <div className="acciones-lista filtros-lista">
            <div className="segmentado" role="group" aria-label="Documentos">
              <button type="button" className={vista === "declaraciones" ? "activo" : ""} aria-pressed={vista === "declaraciones"} onClick={() => setVista("declaraciones")}>Declaraciones</button>
              <button type="button" className={vista === "pendientes" ? "activo" : ""} aria-pressed={vista === "pendientes"} onClick={() => setVista("pendientes")}>Facturas pendientes de DUA{facturas.length > 0 && ` (${facturas.length})`}</button>
            </div>
            <input className="buscador" type="search" aria-label="Buscar importaciones" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            {vista === "declaraciones" && (
              <select aria-label="Situación" value={filtros.situacion} onChange={(e) => poner({ situacion: e.target.value })}>
                <option value="">Todas las situaciones</option>
                {Object.entries(SITUACIONES_DUA).map(([valor, s]) => <option key={valor} value={valor}>{s.nombre}</option>)}
              </select>
            )}
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            {filtros.proveedorId && <button type="button" className="btn small ghost" onClick={() => poner({ proveedorId: "" })}>{declaraciones[0]?.representante || "Proveedor"} ✕</button>}
          </div>
          {vista === "pendientes" && marcadas.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con las facturas seleccionadas">
              <strong>{marcadas.length} {marcadas.length === 1 ? "seleccionada" : "seleccionadas"} · {eur(redondear(marcadas.reduce((t, f) => t + f.total, 0)))}</strong>
              {puede && <button type="button" className="btn small secondary" onClick={registrar}>Registrar DUA</button>}
              <button type="button" className="btn small ghost" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
            </div>
          )}
          {error && <p className="aviso error" role="alert">{error}</p>}
          {(vista === "pendientes" ? pendientes : lista) === null && !error && <p className="muted">Cargando…</p>}
          {hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {vista === "declaraciones" && lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["declaración", "declaraciones"]} exportarComo="importaciones" claveFila={(d) => d.id} onFila={(d) => abrir(d)} vacio={Object.values(filtros).some(Boolean) ? "Sin resultados." : "Sin declaraciones registradas."} />
            </div>
          )}
          {vista === "pendientes" && pendientes && (
            <div className="tarjeta-lista">
              <DataTable tabla={tablaPendientes} nombres={["factura", "facturas"]} exportarComo="facturas-pendientes-de-dua" claveFila={(f) => f.id} vacio="Sin facturas pendientes de DUA." />
            </div>
          )}
        </div>
      )}
    </>
  );
}
