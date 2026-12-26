import { useCallback, useEffect, useMemo, useRef, useState, type DragEvent } from "react";
import { BuzonCorreo } from "../components/BuzonCorreo";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { cuerpoAdjuntoFactura, TIPOS_ADJUNTO_FACTURA } from "../lib/facturasCompra";
import {
  estaPendiente, filtrosDeRecibidas, NOMBRES_FORMATO, resultadoRevision, situacionDeRecibida, SITUACIONES_RECIBIDA, type Buzon, type FiltrosRecibidas, type ListaRecibidas, type Recibida, type RevisionBuzon,
} from "../lib/facturasRecibidas";
import { fecha, fechaHora } from "../lib/format";
import { dineroEn, esEuro } from "../lib/moneda";
import { RutaFicha, useConsulta, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaRecibida } from "./FichaRecibida";

/** El buzón de facturas: lo que envían los proveedores, por correo o subido, hasta que se registra o se rechaza. Cada documento se abre a página completa (/recepcion/{id}). */
export function Recepcion() {
  const toast = useToast();
  const inicial = useConsulta();
  const [lista, setLista] = useState<ListaRecibidas | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosRecibidas>(() => filtrosDeRecibidas(inicial));
  const [buzon, setBuzon] = useState<Buzon | null | undefined>(undefined);
  const [configurando, setConfigurando] = useState(false);
  const [ocupado, setOcupado] = useState("");
  const [fallos, setFallos] = useState<string[]>([]);
  const entrada = useRef<HTMLInputElement>(null);
  const puede = sesion.tienePermiso("recepcion.gestionar");
  const configura = sesion.tienePermiso("empresa.ajustes");

  const consulta = consultaDe({ ...filtros });
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaRecibidas>(`/recepcion/facturas/lista${consulta}`)
      .then((l) => { if (vigente) { setLista({ facturas: l?.facturas ?? [], hayMas: !!l?.hayMas, pendientes: l?.pendientes ?? 0 }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [consulta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);
  useEffect(() => { api.get<{ buzon: Buzon | null }>("/recepcion/buzon").then((r) => setBuzon(r?.buzon ?? null)).catch(() => setBuzon(undefined)); }, []);

  const facturas = useMemo(() => lista?.facturas ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && facturas, {
    // La ficha lee el documento entero, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });
  const poner = (cambio: Partial<FiltrosRecibidas>) => setFiltros((f) => ({ ...f, ...cambio }));

  const columnas = useMemo<Columna<Recibida>[]>(() => [
    { clave: "recepcion", titulo: "Recepción", valor: (r) => r.fechaRecepcion, render: (r) => fechaHora(r.fechaRecepcion) },
    { clave: "proveedor", titulo: "Proveedor", minimo: 160, valor: (r) => r.proveedorTexto ?? "", render: (r) => <>{r.proveedorTexto}{r.proveedorTexto && !r.proveedorId && estaPendiente(r) && <span className="dato-menor">Sin ficha</span>}</> },
    { clave: "factura", titulo: "Nº de factura", valor: (r) => r.numeroFactura ?? "", render: (r) => r.numeroFactura && <span className="mono entero">{r.numeroFactura}</span> },
    { clave: "fecha", titulo: "Fecha", valor: (r) => r.fechaFactura ?? "", render: (r) => r.fechaFactura && fecha(r.fechaFactura) },
    { clave: "documento", titulo: "Documento", minimo: 170, valor: (r) => r.nombreArchivo, render: (r) => <><span className="una-linea" title={r.nombreArchivo}>{r.nombreArchivo}</span><span className="dato-menor">{r.formato ? NOMBRES_FORMATO[r.formato] : ""}</span></> },
    { clave: "origen", titulo: "Origen", minimo: 150, filtro: "opciones", valor: (r) => (r.origen === "Correo" ? "Correo electrónico" : "Subida"),
      render: (r) => (r.origen === "Correo" ? <><span className="una-linea" title={r.remitenteCorreo ?? undefined}>{r.remitenteCorreo ?? "Correo electrónico"}</span>{r.asuntoCorreo && <span className="dato-menor una-linea" title={r.asuntoCorreo}>{r.asuntoCorreo}</span>}</> : <>Subida{r.recibidaPor && <span className="dato-menor">{r.recibidaPor}</span>}</>) },
    { clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (r) => situacionDeRecibida(r).nombre, render: (r) => { const s = situacionDeRecibida(r); return <span className={`pill ${s.clase}`}>{s.nombre}</span>; } },
    ...(facturas.some((r) => r.numeroRegistro) ? [{ clave: "registro", titulo: "Registro", valor: (r) => r.numeroRegistro ?? "", render: (r) => r.numeroRegistro && <span className="mono entero">{r.numeroRegistro}</span> } satisfies Columna<Recibida>] : []),
    { clave: "divisa", titulo: "Divisa", soloExportar: true, valor: (r) => r.divisa ?? "", render: () => null },
    { clave: "base", titulo: "Base", numerica: true, soloExportar: true, valor: (r) => r.baseImponible ?? "", render: () => null },
    { clave: "total", titulo: "Total", numerica: true, valor: (r) => r.total ?? "", suma: facturas.every((r) => esEuro(r.divisa)) ? (t) => dineroEn(null).dinero(t) : undefined, render: (r) => r.total !== null && dineroEn(r.divisa).dinero(r.total) },
  ], [facturas]);
  const tabla = useTabla(columnas, facturas);

  async function subir(ficheros: File[]) {
    if (ficheros.length === 0 || ocupado) return;
    const mal: string[] = [];
    let altas = 0;
    for (const [i, f] of ficheros.entries()) {
      setOcupado(ficheros.length === 1 ? "Subiendo…" : `Subiendo ${i + 1} de ${ficheros.length}…`);
      try {
        const { nombre, contenido } = await cuerpoAdjuntoFactura(f);
        await api.post("/recepcion/facturas", { nombreArchivo: nombre, contenidoBase64: contenido });
        altas++;
      } catch (e) {
        mal.push(`${f.name}: ${e instanceof Error ? e.message : "no se ha podido subir."}`);
      }
    }
    setOcupado("");
    setFallos(mal);
    if (entrada.current) entrada.current.value = "";
    if (altas > 0) {
      toast(altas === 1 ? "Documento subido." : `${altas} documentos subidos.`, "ok");
      cargar();
    }
  }
  async function revisar() {
    setOcupado("Revisando el buzón…");
    try {
      const r = await api.post<RevisionBuzon>("/recepcion/buzon/procesar", {});
      toast(resultadoRevision(r), "ok");
      setFallos(r.noAdmitidos);
      cargar();
    } catch (e) {
      setFallos([e instanceof Error ? e.message : "No se ha podido revisar el buzón."]);
    }
    setOcupado("");
  }
  /** Al terminar con un documento se pasa al siguiente que espera. */
  function hecho(id: string) {
    const filas = tabla.visibles;
    const donde = filas.findIndex((r) => r.id === id);
    const siguiente = [...filas.slice(donde + 1), ...filas.slice(0, Math.max(donde, 0))].find((r) => r.id !== id && estaPendiente(r));
    cargar();
    if (siguiente) abrir({ id: siguiente.id });
    else cerrar();
  }

  const conFiltros = !!filtros.texto || !!filtros.desde || !!filtros.hasta || !!filtros.proveedorId;
  const deUnProveedor = filtros.proveedorId && facturas[0]?.proveedorTexto;
  return (
    <>
      <RutaFicha base="/recepcion" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaRecibida key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} onHecho={hecho} />
        </FichaEnPagina>
      ) : (
        <div onDragOver={puede ? (e: DragEvent) => e.preventDefault() : undefined} onDrop={puede ? (e: DragEvent) => { e.preventDefault(); void subir([...e.dataTransfer.files]); } : undefined}>
          <div className="cabecera-lista">
            <h1>Buzón de facturas</h1>
            <div className="acciones-lista">
              {configura && buzon !== undefined && <button type="button" className="btn small ghost" onClick={() => setConfigurando(true)}>{buzon ? "Buzón de correo" : "Configurar buzón de correo"}</button>}
              {puede && buzon && <button type="button" className="btn small secondary" disabled={!!ocupado} onClick={() => void revisar()}>Revisar buzón</button>}
              {puede && (
                <>
                  <input ref={entrada} type="file" multiple accept={TIPOS_ADJUNTO_FACTURA} hidden aria-label="Seleccionar facturas" onChange={(e) => void subir([...(e.target.files ?? [])])} />
                  <button type="button" className="btn small" disabled={!!ocupado} onClick={() => entrada.current?.click()}>{ocupado || "Subir facturas"}</button>
                </>
              )}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar documentos" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Situación" value={filtros.situacion} onChange={(e) => poner({ situacion: e.target.value })}>
              <option value="">Todas las situaciones</option>
              {SITUACIONES_RECIBIDA.map((s) => <option key={s.valor} value={s.valor}>{s.nombre}{s.valor === "Pendiente" && lista ? ` (${lista.pendientes})` : ""}</option>)}
            </select>
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            {filtros.proveedorId && <button type="button" className="btn small ghost" onClick={() => poner({ proveedorId: "" })}>{deUnProveedor || "Proveedor"} ✕</button>}
          </div>
          {buzon?.ultimoError && <p className="aviso error" role="alert"><span>Buzón de correo: {buzon.ultimoError}</span></p>}
          {fallos.length > 0 && (
            <div className="aviso error" role="alert">
              <span>{fallos.map((f) => <span key={f} className="dato-menor">{f}</span>)}</span>
              <button type="button" className="btn small ghost" onClick={() => setFallos([])}>Cerrar aviso</button>
            </div>
          )}
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["documento", "documentos"]} exportarComo="buzon-de-facturas" claveFila={(r) => r.id} onFila={(r) => abrir(r)}
                vacio={conFiltros ? "Sin resultados." : filtros.situacion === "Pendiente" ? "Sin documentos pendientes." : "Sin documentos."} />
            </div>
          )}
        </div>
      )}
      {configurando && <BuzonCorreo buzon={buzon ?? null} onCerrar={() => setConfigurando(false)} onGuardado={(b) => { setBuzon(b); setConfigurando(false); }} />}
    </>
  );
}
