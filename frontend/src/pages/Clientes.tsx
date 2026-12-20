import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { ESTADOS_RIESGO } from "../components/RiesgoCliente";
import { MarcaBloqueo, tieneBloqueo, useBloqueosVigentes } from "../components/BloqueosTercero";
import { eur } from "../lib/format";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import type { Cliente, RiesgoClienteResumen, RiesgosClientes } from "../lib/tipos";
import { FichaCliente } from "./FichaCliente";
import { CifraActividad, MAESTROS_CLIENTE, useActividadTerceros, useNombresMaestros, VistaRapidaCliente } from "../components/VistaRapidaTercero";

export function Clientes() {
  const toast = useToast();
  const [clientes, setClientes] = useState<Cliente[] | null>(null);
  const [riesgos, setRiesgos] = useState<Map<string, RiesgoClienteResumen>>(new Map());
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verBajas, setVerBajas] = useState(false);
  const [soloBloqueados, setSoloBloqueados] = useState(false);

  const cargar = useCallback(() => {
    api.get<Cliente[]>(verBajas ? "/clientes?incluirInactivos=true" : "/clientes").then(setClientes).catch((e: Error) => setError(e.message));
    api
      .get<RiesgosClientes>("/clientes/riesgos")
      .then((r) => setRiesgos(new Map((r?.clientes ?? []).map((x) => [x.clienteId, x]))))
      .catch(() => setRiesgos(new Map()));
  }, [verBajas]);
  useEffect(cargar, [cargar]);
  // Las marcas de bloqueo se leen de nuevo cada vez que se recarga la lista (al guardar, bloquear o levantar).
  const bloqueos = useBloqueosVigentes(clientes);
  const conBloqueo = useMemo(() => (clientes ?? []).filter((c) => tieneBloqueo("cliente", bloqueos, c.sujetoId)), [clientes, bloqueos]);
  // Ventas del ejercicio de cada cliente (columna) y nombres de forma de pago, comercial y tarifa (vista rápida).
  const actividad = useActividadTerceros("clientes", clientes);
  const maestros = useNombresMaestros(MAESTROS_CLIENTE);

  // La ficha se abre a página completa con su dirección (/clientes/{id}, /clientes/nuevo).
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(clientes, {
    cargar: (id) => api.get<Cliente>(`/clientes/${id}`),
    alFallar: (m) => toast(m, "err"),
  });
  const abrirNuevo = () => abrir(null);
  const abrirEdicion = (c: Cliente) => abrir(c);

  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    const base = soloBloqueados ? conBloqueo : clientes ?? [];
    if (!q) return base;
    return base.filter((c) =>
      [c.codigo, c.nombre, c.nombreComercial, c.nifFiscal, c.nifIva, c.poblacion, c.email].some((v) => (v ?? "").toLowerCase().includes(q)),
    );
  }, [clientes, busqueda, soloBloqueados, conBloqueo]);

  const estado = (c: Cliente) =>
    c.activo === false ? <span className="pill err">De baja</span> : c.esPotencial ? <span className="pill warn">Potencial</span> : <span className="pill ok">Activo</span>;
  const columnas: Columna<Cliente>[] = [
    { clave: "codigo", titulo: "Código", render: (c) => (c.codigo ? <span className="mono">{c.codigo}</span> : "—") },
    { clave: "nombre", titulo: "Razón social", render: (c) => <strong>{c.nombre}</strong> },
    { clave: "comercial", titulo: "Nombre comercial", ocultaConVista: true, render: (c) => c.nombreComercial || "—" },
    { clave: "nif", titulo: "NIF", render: (c) => <span className="mono">{c.nifFiscal ?? c.nifIva ?? "—"}</span> },
    { clave: "poblacion", titulo: "Población", ocultaConVista: true, render: (c) => c.poblacion || "—" },
    { clave: "re", titulo: "Recargo eq.", filtro: "opciones", ocultaConVista: true, render: (c) => (c.recargoEquivalencia ? <span className="pill warn">Sí</span> : "—") },
    {
      clave: "riesgo",
      titulo: "Riesgo",
      filtro: "numero", valor: (c) => riesgos.get(c.id)?.riesgo ?? null, render: (c) => {
        const r = riesgos.get(c.id);
        if (!r) return "—";
        const estado = ESTADOS_RIESGO[r.estado];
        return (
          <span className="num">
            {eur(r.riesgo)}
            {r.limite != null && <span className="muted"> / {eur(r.limite)}</span>}
            {(r.estado === "Superado" || r.estado === "CercaDelLimite") && <span className={`pill ${estado.clase}`}>{estado.nombre}</span>}
          </span>
        );
      },
    },
    ...(actividad
      ? [
          {
            clave: "ventas",
            titulo: `Ventas ${actividad.ejercicio}`,
            numerica: true,
            filtro: "numero",
            valor: (c) => actividad.porTercero.get(c.id)?.base ?? 0,
            render: (c) => <CifraActividad resumen={actividad.porTercero.get(c.id)} ejercicio={actividad.ejercicio} />,
            suma: (t) => eur(t),
          } satisfies Columna<Cliente>,
        ]
      : []),
    {
      clave: "estado",
      titulo: "Estado",
      filtro: "opciones", valor: (c) => (c.activo === false ? "De baja" : c.esPotencial ? "Potencial" : "Activo"), render: (c) => (
        <span className="marcas">
          {estado(c)}
          {c.sujetoId && <MarcaBloqueo rol="cliente" lista={bloqueos.get(c.sujetoId) ?? []} />}
        </span>
      ),
    },
  ];
  // Orden y filtros de la tabla: se conservan al abrir una ficha y marcan el anterior y el siguiente.
  const tabla = useTabla(columnas, filtrados);

  return (
    <>
      <RutaFicha base="/clientes" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaCliente
            key={ficha.apertura}
            cliente={ficha.registro}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar}
            onGuardado={(_, mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }}
            onCambio={cargar}
          />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Clientes</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar clientes" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(conBloqueo.length > 0 || soloBloqueados) && (
                <button type="button" className={soloBloqueados ? "btn small ghost" : "btn small secondary"} aria-pressed={soloBloqueados} onClick={() => setSoloBloqueados((v) => !v)}>
                  Con bloqueo <span className="cuenta">{conBloqueo.length}</span>
                </button>
              )}
              <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                {verBajas ? "Mostrando bajas" : "Incluir bajas"}
              </button>
              <button className="btn small" onClick={abrirNuevo}>+ Nuevo cliente</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {clientes === null && !error && <p className="muted">Cargando…</p>}

          {clientes && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["cliente", "clientes"]}
                claveFila={(c) => c.id}
                onFila={abrirEdicion}
                etiquetaFila={(c) => c.nombreComercial || c.nombre}
                vistaRapida={(c) => (
                  <VistaRapidaCliente
                    key={c.id}
                    cliente={c}
                    riesgo={riesgos.get(c.id)}
                    bloqueos={c.sujetoId ? bloqueos.get(c.sujetoId) ?? [] : []}
                    maestros={maestros}
                    marcas={estado(c)}
                  />
                )}
                vacio={
                  busqueda ? "Ningún cliente coincide con la búsqueda." : soloBloqueados ? "Ningún cliente tiene bloqueos ni avisos vigentes." : "Aún no hay clientes. Crea el primero."
                }
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
