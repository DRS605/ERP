import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { eur, fecha } from "../lib/format";
import { filtrosDePeticiones, filtrosPeticionesApi, SITUACIONES_PETICION, type FiltrosPeticiones, type ListaPeticiones, type ResumenPeticion } from "../lib/peticionesOferta";
import { RutaFicha, useAnotarConsulta, useConsulta, useFichaDeLista, useIr } from "../lib/ruta";
import { gestionaCompras } from "../lib/solicitudesCompra";
import { useToast } from "../lib/toast";
import { FichaPeticionOferta, NuevaPeticionOferta } from "./FichaPeticionOferta";

/** Las peticiones de oferta a proveedores. Cada una se abre a página completa (/peticiones-oferta/{id}). */
export function PeticionesOferta() {
  const toast = useToast();
  const ir = useIr();
  const inicial = useConsulta();
  const [lista, setLista] = useState<ListaPeticiones | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosPeticiones>(() => filtrosDePeticiones(inicial));

  const consulta = consultaDe(filtrosPeticionesApi(filtros));
  useAnotarConsulta(consultaDe({ ...filtros }));
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaPeticiones>(`/compras/peticiones-oferta/lista${consulta}`)
      .then((l) => { if (vigente) { setLista({ peticiones: l?.peticiones ?? [], hayMas: !!l?.hayMas }); setError(""); } }).catch((e: Error) => { if (vigente) setError(e.message); });
    return () => { vigente = false; };
  }, [consulta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => { clearTimeout(espera); parar?.(); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);

  const peticiones = useMemo(() => lista?.peticiones ?? [], [lista]);
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(lista && peticiones, {
    // La ficha la lee entera, esté o no en la lista.
    cargar: (id) => Promise.resolve({ id }),
    alFallar: (m) => toast(m, "err"),
  });
  const poner = (cambio: Partial<FiltrosPeticiones>) => setFiltros((f) => ({ ...f, ...cambio }));

  const columnas = useMemo<Columna<ResumenPeticion>[]>(() => [
    { clave: "numero", titulo: "Número", valor: (p) => p.numero, render: (p) => <strong className="mono entero">{p.numero}</strong> },
    { clave: "fecha", titulo: "Fecha", valor: (p) => p.fecha, render: (p) => fecha(p.fecha) },
    { clave: "asunto", titulo: "Asunto", minimo: 160, valor: (p) => p.asunto ?? p.texto, render: (p) => <><span className="dos-lineas">{p.asunto ?? p.texto}</span>{p.asunto && <span className="dato-menor dos-lineas">{p.texto}</span>}</> },
    { clave: "proveedores", titulo: "Proveedores", minimo: 140, valor: (p) => p.proveedores.join(", "), render: (p) => <span className="dos-lineas">{p.proveedores.join(", ")}</span> },
    { clave: "respuestas", titulo: "Respuestas", numerica: true, valor: (p) => p.respuestas, render: (p) => (p.proveedores.length > 0 ? `${p.respuestas} de ${p.proveedores.length}` : "") },
    { clave: "limite", titulo: "Fecha límite", valor: (p) => p.fechaLimite ?? "", render: (p) => p.fechaLimite && (p.vencida ? <span className="mal">{fecha(p.fechaLimite)}</span> : fecha(p.fechaLimite)) },
    { clave: "comprador", titulo: "Comprador", filtro: "opciones", valor: (p) => p.comprador ?? "", render: (p) => p.comprador },
    {
      clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (p) => SITUACIONES_PETICION[p.situacion]?.nombre ?? p.situacion,
      render: (p) => <><span className={`pill ${SITUACIONES_PETICION[p.situacion]?.clase ?? ""}`}>{SITUACIONES_PETICION[p.situacion]?.nombre ?? p.situacion}</span>{p.pedidos.length > 0 && <span className="dato-menor mono">{p.pedidos.join(", ")}</span>}</>,
    },
    { clave: "mejor", titulo: "Mejor precio", numerica: true, valor: (p) => p.mejorTotal, suma: (t) => eur(t), render: (p) => (p.mejorTotal > 0 ? eur(p.mejorTotal) : "") },
  ], []);
  const tabla = useTabla(columnas, peticiones);
  const conFiltros = Object.values(filtros).some(Boolean);

  return (
    <>
      <RutaFicha base="/peticiones-oferta" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaPeticionOferta key={ficha.apertura} id={ficha.registro.id} onCerrar={cerrar} onCambio={cargar} onRepetir={(id) => ir?.(`/peticiones-oferta/nuevo?copia=${id}`)} />
        </FichaEnPagina>
      ) : ficha ? (
        <FichaEnPagina>
          <NuevaPeticionOferta key={ficha.apertura} consulta={ficha.consulta} onCerrar={cerrar} onHecha={(p) => { toast(`Petición ${p.numero} creada.`, "ok"); cargar(); abrir({ id: p.id }); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Peticiones de oferta</h1>
            <div className="acciones-lista">{gestionaCompras() && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nueva petición</button>}</div>
          </div>
          <div className="acciones-lista filtros-lista">
            <input className="buscador" type="search" aria-label="Buscar peticiones de oferta" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
            <select aria-label="Situación" value={filtros.situacion} onChange={(e) => poner({ situacion: e.target.value })}>
              <option value="">Todas las situaciones</option>
              <option value="Pendientes">Sin finalizar</option>
              {Object.entries(SITUACIONES_PETICION).map(([valor, s]) => <option key={valor} value={valor}>{s.nombre}</option>)}
            </select>
            <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
            <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["petición", "peticiones"]} exportarComo="peticiones-oferta" claveFila={(p) => p.id} onFila={(p) => abrir(p)} vacio={conFiltros ? "Sin resultados." : "Sin peticiones de oferta."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
