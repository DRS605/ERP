import { useCallback, useEffect, useMemo, useState } from "react";
import { DarDeBaja } from "../components/DarDeBaja";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import {
  consultaDe, estadoDocumento, ESTADOS_DOCUMENTO, listaDeTipo, motivoVale, nombreTipoDocumento, SIN_FILTROS_DOCUMENTOS, TIPOS_SUELTOS, useMotivosAlmacen,
  type EstadoDocumento, type FiltrosDocumentos, type ListaDocumentos, type ResumenDocumento, type TipoDocumento,
} from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import type { Almacen } from "../lib/movimientosStock";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaDocumentoAlmacen } from "./FichaDocumentoAlmacen";

/**
 * Entradas, salidas, consumos y regularizaciones con su número, su motivo y quién las hizo; o, aparte, los traspasos con lo que está en camino.
 * Cada uno se abre a página completa (/documentos-almacen/{id}, /traspasos/{id}).
 */
export function DocumentosAlmacen({ traspasos = false }: { traspasos?: boolean }) {
  const toast = useToast();
  const [lista, setLista] = useState<ListaDocumentos | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosDocumentos>(SIN_FILTROS_DOCUMENTOS);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [motivos] = useMotivosAlmacen();
  const [caducado, setCaducado] = useState(false);
  const puede = sesion.tienePermiso("inventario.gestionar");

  const base = listaDeTipo(traspasos ? "Traspaso" : "Entrada");
  const consulta = consultaDe(traspasos ? { ...filtros, tipo: "Traspaso" } : filtros.tipo ? filtros : { ...filtros, sinTraspasos: "true" });
  const filtrado = Object.values(filtros).some(Boolean);
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaDocumentos>(`/inventario/documentos${consulta}`)
      .then((l) => { if (vigente) { setLista({ documentos: l?.documentos ?? [], hayMas: !!l?.hayMas }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [consulta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => {
      clearTimeout(espera);
      parar?.();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);
  useEffect(() => void leerAlmacenes().then(setAlmacenes), []);

  const documentos = useMemo(() => lista?.documentos ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && documentos, {
    // La ficha lee el documento entero, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });

  const poner = (cambio: Partial<FiltrosDocumentos>) => setFiltros((f) => ({ ...f, ...cambio }));
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/inventario/documentos/lista.${formato}${consulta}`, `${base.slice(1)}.${formato}`).catch((e: Error) => toast(e.message, "err"));

  const columnas = useMemo<Columna<ResumenDocumento>[]>(() => traspasos ? [
    { clave: "fecha", titulo: "Fecha", valor: (d) => d.fecha, render: (d) => fecha(d.fecha) },
    { clave: "numero", titulo: "Número", valor: (d) => d.numero ?? "", render: (d) => <strong className="mono entero">{d.numero}</strong> },
    { clave: "origen", titulo: "Sale de", filtro: "opciones", render: (d) => d.almacen },
    { clave: "destino", titulo: "Va a", filtro: "opciones", render: (d) => d.almacenDestino },
    { clave: "articulos", titulo: "Artículos", render: (d) => d.articulos },
    { clave: "motivo", titulo: "Motivo", filtro: "opciones", render: (d) => d.motivo },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (d) => estadoDocumento(d).nombre, render: (d) => <span className={`pill ${estadoDocumento(d).clase}`}>{estadoDocumento(d).nombre}</span> },
    { clave: "llego", titulo: "Llegó", valor: (d) => d.llego ?? "", render: (d) => <>{d.llego && fecha(d.llego)}{d.conDiferencias && <span className="dato-menor mal">Con diferencias</span>}</> },
    { clave: "usuario", titulo: "Lo hizo", filtro: "opciones", render: (d) => d.usuario },
  ] : [
    { clave: "fecha", titulo: "Fecha", valor: (d) => d.fecha, render: (d) => fecha(d.fecha) },
    { clave: "numero", titulo: "Número", valor: (d) => d.numero ?? "", render: (d) => (d.numero ? <strong className="mono entero">{d.numero}</strong> : <span className="pill warn">Borrador</span>) },
    { clave: "tipo", titulo: "Tipo", filtro: "opciones", render: (d) => nombreTipoDocumento(d.tipo) },
    { clave: "motivo", titulo: "Motivo", filtro: "opciones", render: (d) => d.motivo },
    { clave: "articulos", titulo: "Artículos", render: (d) => d.articulos },
    ...(almacenes.length > 1 ? [{ clave: "almacen", titulo: "Almacén", filtro: "opciones" as const, render: (d: ResumenDocumento) => d.almacen }] : []),
    { clave: "quien", titulo: "De quién o para quién", valor: (d) => d.proveedor ?? d.persona ?? "", render: (d) => <>{d.proveedor ?? d.persona}{d.referencia && <span className="dato-menor mono">{d.referencia}</span>}</> },
    { clave: "usuario", titulo: "Lo hizo", filtro: "opciones", render: (d) => d.usuario },
    // Lo anulado y lo que no se ha registrado no cambian el valor del almacén.
    {
      clave: "importe", titulo: "Valor", numerica: true, valor: (d) => (d.estado === "Registrado" ? d.importe : 0), suma: (t) => eur(t),
      render: (d) => (d.estado === "Anulado" ? <><s className="muted">{eur(d.importe)}</s><span className="dato-menor">Anulado</span></> : d.estado === "Registrado" && <span className={d.importe < 0 ? "neg" : undefined}>{eur(d.importe)}</span>),
    },
  ], [almacenes.length, traspasos]);
  const tabla = useTabla(columnas, documentos);

  return (
    <>
      <RutaFicha base={base} {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaDocumentoAlmacen key={ficha.apertura} id={ficha.registro?.id ?? null} tipoNuevo={traspasos ? "Traspaso" : undefined} consulta={ficha.consulta} onCerrar={cerrar} onCambio={cargar}
            onGuardado={(d, mensaje) => { toast(mensaje, "ok"); cargar(); abrir({ id: d.id }); }}
            onEliminado={() => { toast("Borrador eliminado.", "ok"); cargar(); cerrar(); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>{traspasos ? "Traspasos" : "Entradas y salidas"}</h1>
            <div className="acciones-lista">
              <button type="button" className="btn small terciario" onClick={() => void descargar("pdf")}>PDF</button>
              {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
              {puede && !traspasos && <button type="button" className="btn small secondary" onClick={() => setCaducado(true)}>Dar de baja lo caducado</button>}
              {puede && <button type="button" className="btn small" onClick={() => abrir(null, new URLSearchParams(filtros.tipo ? { tipo: filtros.tipo } : {}))}>{traspasos ? "+ Nuevo traspaso" : "+ Nuevo documento"}</button>}
            </div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label={traspasos ? "Buscar traspasos" : "Buscar documentos"} placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            {!traspasos && (
              <select aria-label="Tipo" value={filtros.tipo} onChange={(e) => poner({ tipo: e.target.value as "" | TipoDocumento })}>
                <option value="">Todos los tipos</option>
                {TIPOS_SUELTOS.map((t) => <option key={t.valor} value={t.valor}>{t.plural}</option>)}
              </select>
            )}
            <select aria-label="Estado" value={filtros.estado} onChange={(e) => poner({ estado: e.target.value as "" | EstadoDocumento })}>
              <option value="">Todos los estados</option>
              {Object.entries(ESTADOS_DOCUMENTO).filter(([valor]) => traspasos || valor !== "Enviado").map(([valor, x]) => <option key={valor} value={valor}>{traspasos && valor === "Registrado" ? "Recibido" : x.nombre}</option>)}
            </select>
            {almacenes.length > 1 && (
              <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
                <option value="">Todos los almacenes</option>
                {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
              </select>
            )}
            <select aria-label="Motivo" value={filtros.motivoId} onChange={(e) => poner({ motivoId: e.target.value })}>
              <option value="">Todos los motivos</option>
              {motivos.filter((m) => !traspasos || motivoVale(m, "Traspaso")).map((m) => <option key={m.id} value={m.id}>{m.nombre}</option>)}
            </select>
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Hay más documentos de los que caben. Acorta las fechas o busca algo concreto para verlos.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={traspasos ? ["traspaso", "traspasos"] : ["documento", "documentos"]} exportarComo={base.slice(1)} claveFila={(d) => d.id} onFila={(d) => abrir(d)}
                vacio={filtrado ? "Ninguno coincide con la búsqueda." : traspasos ? "No hay ningún traspaso." : "No hay ningún documento de almacén."} />
            </div>
          )}
          {caducado && <DarDeBaja almacenId={filtros.almacenId || undefined} onCerrar={() => setCaducado(false)} />}
        </div>
      )}
    </>
  );
}
