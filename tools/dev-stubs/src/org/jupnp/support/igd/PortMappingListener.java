package org.jupnp.support.igd;
/** DEV STAND-IN ONLY: jupnp (UPnP port mapping for Forge's own online play). Not used by our bridge. */
public class PortMappingListener {
    protected java.util.Map<Object, java.util.List<org.jupnp.support.model.PortMapping>> activePortMappings = new java.util.HashMap<>();
    public PortMappingListener(org.jupnp.support.model.PortMapping portMapping) {}
    public synchronized void deviceAdded(org.jupnp.registry.Registry registry, org.jupnp.model.meta.Device device) {}
    protected void handleFailureMessage(String message) {}
}
