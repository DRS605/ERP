import { useCallback, useEffect, useMemo, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { RevisarPeriodicas } from "../components/RevisarPeriodicas";
import { api } from "../lib/cliente";
import { cuantasVan, ESTADOS_PERIODICA, nombrePeriodicidad, tieneAlgoPorHacer, type PeriodicaEnLista } from "../lib/facturasPeriodicas";
import { eur, fecha } from "../lib/format";
import { dineroEn } from "../lib/moneda";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaFacturaPeriodica } from "./FichaFacturaPeriodica";

interface Emitidas { emitidas: number; omitidas?: string[]; avisos?: string[] }
const comoSale = (r: PeriodicaEnLista) => `${r.emisionAutomatica ? "Sola" : "A mano"}${r.enviarPorCorreo ? " y por correo" : ""}`;

/** Lo que se factura cada cierto tiempo: qué toca, qué no ha podido salir y cuánto supone al mes. Cada una se abre a página completa (/facturas-recurrentes/{id}). */
export function FacturasRecurrentes() {
  const toast = useToast();
  const puede = sesion.tienePermiso("factura.emitir");
  const [lista, setLista] = useState<PeriodicaEnLista[] | null>(null);
  const [error, setError] = useState("");
  const [terminadas, setTerminadas] = useState(false);
  const [porHacer, setPorHacer] = useState(false);
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [emitiendo, setEmitiendo] = useState<PeriodicaEnLista[] | null>(null);
  const [revisando, setRevisando] = useState<PeriodicaEnLista[] | null>(null);
  /** Lo que hay que saber de las que se han emitido o no han podido salir. */
  const [quePaso, setQuePaso] = useState<string[]>([]);

  const cargar = useCallback(() => {
    api.get<PeriodicaEnLista[]>("/facturas-recurrentes").then((l) => { setLista(Array.isArray(l) ? l : []); setError(""); }).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const todas = useMemo(() => lista ?? [], [lista]);
  const visibles = useMemo(() => todas.filter((r) => (terminadas || r.estado !== "Terminada" || tieneAlgoPorHacer(r)) && (!porHacer || tieneAlgoPorHacer(r))), [todas, terminadas, porHacer]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && todas, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  const tocan = todas.filter((r) => r.tocaEmitir);
  const conAlgo = todas.filter(tieneAlgoPorHacer).length;
  const acabadas = todas.filter((r) => r.estado === "Terminada").length;
  const marcadas = todas.filter((r) => elegidas.has(r.id));
  const marcar = (claves: string[], si: boolean) => setElegidas((antes) => marcarFilas(antes, claves, si));

  /** Una a una: si alguna no se puede, las demás sí, y se dice cuál. */
  async function cambiarEstado(cuales: PeriodicaEnLista[], activa: boolean) {
    const fallos: string[] = [];
    for (const r of cuales) {
      try {
        await api.post(`/facturas-recurrentes/${r.id}/estado`, { activa });
      } catch (e) {
        fallos.push(`«${r.nombre}»: ${e instanceof Error ? e.message : "no se pudo cambiar."}`);
      }
    }
    const hechas = cuales.length - fallos.length;
    if (hechas > 0) toast(activa ? (hechas === 1 ? "Vuelve a facturarse." : `Vuelven a facturarse ${hechas}.`) : hechas === 1 ? "Queda pausada." : `Quedan pausadas ${hechas}.`, "ok");
    setQuePaso(fallos);
    setElegidas(new Set());
    cargar();
  }
  async function emitir() {
    const r = await api.post<Emitidas>("/facturas-recurrentes/procesar", { ids: emitiendo!.map((x) => x.id) });
    setEmitiendo(null);
    setElegidas(new Set());
    setQuePaso([...(r.omitidas ?? []), ...(r.avisos ?? [])]);
    toast(r.emitidas === 0 ? "No se ha emitido ninguna." : r.emitidas === 1 ? "Emitida 1 factura." : `Emitidas ${r.emitidas} facturas.`, r.emitidas === 0 ? "err" : "ok");
    cargar();
  }

  const columnas = useMemo<Columna<PeriodicaEnLista>[]>(() => [
    ...(puede ? [{
      clave: "marca", titulo: "", cabecera: (v: PeriodicaEnLista[]) => <MarcaFilas claves={v.map((r) => r.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Elegir todas" />,
      render: (r: PeriodicaEnLista) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[r.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Elegir ${r.nombre}`} /></span>,
    }] : []),
    {
      clave: "nombre", titulo: "Nombre", minimo: 160, valor: (r) => r.nombre,
      render: (r) => (
        <>
          <strong>{r.nombre}</strong>
          {r.ultimoFallo && <span className="dato-menor mal">{r.ultimoFallo}</span>}
          {r.tocaRevisar && <span className="dato-menor mal">Toca revisar sus precios</span>}
          {r.sinFacturar > 0 && <span className="dato-menor mal">{r.sinFacturar === 1 ? "Quedó 1 sin facturar" : `Quedaron ${r.sinFacturar} sin facturar`}</span>}
        </>
      ),
    },
    { clave: "cliente", titulo: "Cliente", minimo: 130, valor: (r) => r.clienteNombre, render: (r) => r.clienteNombre },
    { clave: "cada", titulo: "Cada cuánto", filtro: "opciones", valor: (r) => nombrePeriodicidad(r.periodicidad), render: (r) => nombrePeriodicidad(r.periodicidad) },
    { clave: "proxima", titulo: "Próxima", valor: (r) => (r.estado === "Terminada" ? "" : r.proximaEmision), render: (r) => (r.estado === "Terminada" ? "" : (
      <>{fecha(r.proximaEmision)}{r.tocaEmitir && <span className="dato-menor mal">Toca emitirla</span>}{r.ultimaCuota > 0 && <span className="dato-menor entero">Van {cuantasVan(r)}</span>}</>
    )) },
    { clave: "van", titulo: "Van", soloExportar: true, numerica: true, valor: (r) => r.ultimaCuota, render: () => null },
    { clave: "ultima", titulo: "Última factura", soloExportar: true, valor: (r) => r.ultimaEmision ?? "", render: () => null },
    { clave: "fin", titulo: "Termina el", soloExportar: true, valor: (r) => r.fechaFin ?? "", render: () => null },
    { clave: "precios", titulo: "Precios", filtro: "opciones", valor: (r) => (r.segunTarifa ? "Los del día" : "Fijos"), render: (r) => <>{r.segunTarifa ? "Los del día" : "Fijos"}{r.proximaRevision && <span className="dato-menor">Revisión: <span className="entero">{fecha(r.proximaRevision)}</span></span>}</> },
    { clave: "sale", titulo: "Cómo sale", filtro: "opciones", valor: comoSale, render: comoSale },
    { clave: "responsable", titulo: "Se avisa a", soloExportar: true, valor: (r) => r.responsableNombre ?? "", render: () => null },
    { clave: "total", titulo: "Importe", numerica: true, valor: (r) => r.total, render: (r) => dineroEn(r.divisa).dinero(r.total) },
    // Solo suma lo que se está facturando.
    { clave: "alMes", titulo: "Al mes, sin IVA", numerica: true, valor: (r) => (r.activa ? r.alMes ?? 0 : 0), suma: (t) => eur(t), render: (r) => (r.activa && r.alMes !== null && r.alMes !== undefined ? eur(r.alMes) : "") },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (r) => ESTADOS_PERIODICA[r.estado].nombre, render: (r) => <span className={`pill ${ESTADOS_PERIODICA[r.estado].clase}`}>{ESTADOS_PERIODICA[r.estado].nombre}</span> },
    // eslint-disable-next-line react-hooks/exhaustive-deps
  ], [puede, elegidas]);
  const tabla = useTabla(columnas, visibles);

  return (
    <>
      <RutaFicha base="/facturas-recurrentes" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...(ficha.registro ? navegacion(tabla.visibles) : {})}>
          <FichaFacturaPeriodica key={ficha.apertura} id={ficha.registro?.id ?? null} consulta={ficha.consulta} onCerrar={cerrar} onCambio={cargar}
            onCreada={(r) => { toast("Factura periódica creada.", "ok"); cargar(); abrir({ id: r.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Facturación periódica</h1>
            <div className="acciones-lista">
              {(conAlgo > 0 || porHacer) && <button type="button" className={porHacer ? "btn small ghost" : "btn small secondary"} aria-pressed={porHacer} onClick={() => setPorHacer((v) => !v)}>{porHacer ? "Mostrando las que tienen algo por hacer" : "Con algo por hacer"} <span className="cuenta">{conAlgo}</span></button>}
              {(acabadas > 0 || terminadas) && <button type="button" className={terminadas ? "btn small ghost" : "btn small secondary"} aria-pressed={terminadas} onClick={() => setTerminadas((v) => !v)}>{terminadas ? "Mostrando terminadas" : "Incluir terminadas"} <span className="cuenta">{acabadas}</span></button>}
              {puede && tocan.length > 0 && <button type="button" className="btn small secondary" onClick={() => setEmitiendo(tocan)}>Emitir las que tocan <span className="cuenta">{tocan.length}</span></button>}
              {puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva factura periódica</button>}
            </div>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {quePaso.length > 0 && (
            <div className="aviso" role="status">
              <ul className="lista-avisos">{quePaso.map((q) => <li key={q}>{q}</li>)}</ul>
              <button type="button" className="btn small ghost" onClick={() => setQuePaso([])}>Entendido</button>
            </div>
          )}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {marcadas.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con las elegidas">
              <strong>{marcadas.length === 1 ? "1 elegida" : `${marcadas.length} elegidas`}</strong>
              {marcadas.some((r) => r.estado !== "Terminada") && <button type="button" className="btn small secondary" onClick={() => setRevisando(marcadas.filter((r) => r.estado !== "Terminada"))}>Revisar los precios</button>}
              {marcadas.some((r) => r.tocaEmitir) && <button type="button" className="btn small secondary" onClick={() => setEmitiendo(marcadas.filter((r) => r.tocaEmitir))}>Emitir las que tocan</button>}
              {marcadas.some((r) => r.estado === "Activa") && <button type="button" className="btn small secondary" onClick={() => void cambiarEstado(marcadas.filter((r) => r.estado === "Activa"), false)}>Pausar</button>}
              {marcadas.some((r) => r.estado === "Pausada") && <button type="button" className="btn small secondary" onClick={() => void cambiarEstado(marcadas.filter((r) => r.estado === "Pausada"), true)}>Reanudar</button>}
              <button type="button" className="btn small ghost" onClick={() => setElegidas(new Set())}>Quitar la selección</button>
            </div>
          )}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["factura periódica", "facturas periódicas"]} exportarComo="facturas-periodicas" claveFila={(r) => r.id} onFila={(r) => abrir(r)}
                vacio={todas.length > 0 ? "Ninguna coincide." : "Aún no hay ninguna. Sirven para lo que se factura igual cada cierto tiempo: alquileres, cuotas, mantenimientos."} />
            </div>
          )}
        </div>
      )}
      {emitiendo && (
        <Confirmacion titulo={emitiendo.length === 1 ? `Emitir «${emitiendo[0].nombre}»` : `Emitir ${emitiendo.length} facturas`} textoAceptar="Emitir" onAceptar={emitir} onCancelar={() => setEmitiendo(null)}>
          {emitiendo.length === 1 ? `Sale una factura a ${emitiendo[0].clienteNombre}` : `Sale una factura de cada una: ${emitiendo.slice(0, 5).map((r) => `«${r.nombre}»`).join(", ")}${emitiendo.length > 5 ? ` y ${emitiendo.length - 5} más` : ""}`}, con fecha de hoy.
          {" "}Una vez {emitiendo.length === 1 ? "emitida" : "emitidas"} solo se {emitiendo.length === 1 ? "puede" : "pueden"} anular o rectificar.
        </Confirmacion>
      )}
      {revisando && <RevisarPeriodicas periodicas={revisando} onCerrar={() => setRevisando(null)} onHecho={(mensaje) => { setRevisando(null); setElegidas(new Set()); toast(mensaje, "ok"); cargar(); }} />}
    </>
  );
}
