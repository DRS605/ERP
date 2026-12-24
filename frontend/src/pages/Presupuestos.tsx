import { useCallback, useEffect, useMemo, useState } from "react";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha, fechaHora } from "../lib/format";
import { caducaPronto, FILTRO_SITUACIONES, filtrosDeConsulta, situacionPresupuesto, type FiltrosPresupuestos, type ListaPresupuestos, type ResumenPresupuesto } from "../lib/presupuestos";
import { RutaFicha, useConsulta, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaPresupuesto } from "./FichaPresupuesto";
import { NuevoPresupuesto } from "./NuevoPresupuesto";

/** Los presupuestos: qué se ha ofrecido, hasta cuándo vale, qué ha contestado cada cliente y en qué ha acabado. Cada uno se abre a página completa (/presupuestos/{id}). */
export function Presupuestos() {
  const toast = useToast();
  const inicial = useConsulta();
  const [lista, setLista] = useState<ListaPresupuestos | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosPresupuestos>(() => filtrosDeConsulta(inicial));
  const puede = sesion.tienePermiso("factura.emitir");

  const consulta = consultaDe(filtros);
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaPresupuestos>(`/presupuestos/lista${consulta}`)
      .then((l) => { if (vigente) { setLista({ presupuestos: l?.presupuestos ?? [], hayMas: !!l?.hayMas }); setError(""); } })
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

  const presupuestos = useMemo(() => lista?.presupuestos ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string; enviar?: boolean }>(lista && presupuestos, {
    // La ficha lee el presupuesto entero, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });

  const poner = (cambio: Partial<FiltrosPresupuestos>) => setFiltros((f) => ({ ...f, ...cambio }));
  const columnas = useMemo<Columna<ResumenPresupuesto>[]>(() => [
    { clave: "fecha", titulo: "Fecha", valor: (p) => p.fecha, render: (p) => fecha(p.fecha) },
    { clave: "numero", titulo: "Número", valor: (p) => p.numeroCompleto, render: (p) => <><strong className="mono entero">{p.numeroCompleto}</strong>{p.referencia && <span className="dato-menor entero">{p.referencia}</span>}</> },
    { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (p) => p.clienteNombre, render: (p) => <>{p.clienteNombre}{p.atencionDe && <span className="dato-menor">{p.atencionDe}</span>}{p.facturarANombre && <span className="dato-menor">Se factura a {p.facturarANombre}</span>}</> },
    { clave: "paga", titulo: "Se factura a", soloExportar: true, valor: (p) => p.facturarANombre ?? "", render: () => null },
    { clave: "validez", titulo: "Vale hasta", valor: (p) => p.validez, render: (p) => <>{fecha(p.validez)}{caducaPronto(p) && <span className="dato-menor mal">{caducaPronto(p)}</span>}</> },
    {
      clave: "estado", titulo: "Estado", filtro: "opciones", valor: (p) => situacionPresupuesto(p).nombre,
      render: (p) => <><span className={`pill ${situacionPresupuesto(p).clase}`}>{situacionPresupuesto(p).nombre}</span>{(p.acaboEn || p.motivoRechazo) && <span className="dato-menor dos-lineas" title={p.acaboEn ?? p.motivoRechazo ?? ""}>{p.acaboEn ?? p.motivoRechazo}</span>}</>,
    },
    { clave: "acabo", titulo: "Acabó en", soloExportar: true, valor: (p) => p.acaboEn ?? "", render: () => null },
    { clave: "motivo", titulo: "Motivo del rechazo", soloExportar: true, valor: (p) => p.motivoRechazo ?? "", render: () => null },
    { clave: "comercial", titulo: "Comercial", filtro: "opciones", valor: (p) => p.comercialNombre ?? "", render: (p) => p.comercialNombre && <span className="una-linea" title={p.comercialNombre}>{p.comercialNombre}</span> },
    { clave: "referencia", titulo: "Su referencia", soloExportar: true, valor: (p) => p.referencia ?? "", render: () => null },
    { clave: "atencion", titulo: "A la atención de", soloExportar: true, valor: (p) => p.atencionDe ?? "", render: () => null },
    { clave: "enviado", titulo: "Enviado", soloExportar: true, valor: (p) => (p.enviadoEn ? fechaHora(p.enviadoEn) : ""), render: () => null },
    { clave: "pago", titulo: "Forma de pago", soloExportar: true, valor: (p) => p.formaPagoNombre ?? "", render: () => null },
    { clave: "base", titulo: "Base", numerica: true, valor: (p) => p.base, suma: (t) => eur(t), render: (p) => eur(p.base) },
    { clave: "total", titulo: "Total", numerica: true, valor: (p) => p.total, suma: (t) => eur(t), render: (p) => <><strong>{eur(p.total)}</strong><EnSuMoneda divisa={p.divisa} importe={p.totalDivisa} /></> },
  ], []);
  const tabla = useTabla(columnas, presupuestos);

  return (
    <>
      <RutaFicha base="/presupuestos" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaPresupuesto key={ficha.apertura} id={ficha.registro.id} enviar={ficha.registro.enviar} onCerrar={cerrar} onCambio={cargar} onAbrir={(id) => abrir({ id })} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevoPresupuesto key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar}
            onHecho={(p, enviar) => { toast(`Presupuesto ${p.numeroCompleto} guardado.`, "ok"); cargar(); abrir({ id: p.id, enviar }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Presupuestos</h1>
            <div className="acciones-lista">{puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nuevo presupuesto</button>}</div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar presupuestos" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Estado" value={filtros.situacion} onChange={(e) => poner({ situacion: e.target.value })}>
              <option value="">Todos los estados</option>
              {FILTRO_SITUACIONES.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
            <label className="entre-fechas">Caducan hasta <input type="date" value={filtros.caducaHasta} onChange={(e) => poner({ caducaHasta: e.target.value })} /></label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Hay más presupuestos de los que caben. Acorta las fechas o busca algo concreto para verlos.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["presupuesto", "presupuestos"]} exportarComo="presupuestos" claveFila={(p) => p.id} onFila={(p) => abrir({ id: p.id })}
                vacio={Object.values(filtros).some(Boolean) ? "Ninguno coincide con la búsqueda." : "Aún no hay presupuestos."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
