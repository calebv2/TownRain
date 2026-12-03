#if !QUEST
using System.Collections.Generic;
using Alta.Chunks;
using Alta.Networking;
using ATT.Saving;
using UnityEngine;

internal static class SnowEncounters
{
    sealed class Spawned
    {
        internal NetworkEntity Entity;
        internal bool Snowman;
        internal Pickup.PickupHandler Grabbed;
        internal bool Claimed;
        internal void Detach()
        {
            if(Entity && Entity.CommonPickup && Grabbed!=null)
                Entity.CommonPickup.PickupGrabbed-=Grabbed;
        }
    }
    static readonly System.Random random=new System.Random();
    static readonly List<Spawned> items=new List<Spawned>();
    static readonly List<Vector3> players=new List<Vector3>();
    static readonly Dictionary<string,NetworkPrefab> prefabs=new Dictionary<string,NetworkPrefab>();
    static float next;
    static int generation, total;
    static bool madeSnowman;

    internal static void Reset()
    {
        foreach(var entry in items)
        {
            entry.Detach();
            if(entry.Entity && !entry.Entity.IsBeingDestroyed && !entry.Claimed &&
               !(entry.Entity.CommonPickup && entry.Entity.CommonPickup.IsDocked))
                entry.Entity.SceneDestroy();
        }
        items.Clear(); next=0; total=0; madeSnowman=false;
    }

    internal static void Tick(bool snow,int id,float now)
    {
        if(!snow || generation!=id)
        {
            if(next!=0 || items.Count!=0) Reset();
            generation=id;
            if(!snow) return;
        }
        if(now<next) return;
        next=now+random.Next(25,51);
        for(int i=items.Count-1;i>=0;i--)
        {
            var row=items[i];
            if(!row.Entity || row.Entity.IsBeingDestroyed || row.Claimed ||
               (row.Entity.CommonPickup && row.Entity.CommonPickup.IsDocked))
            { row.Detach(); items.RemoveAt(i); }
        }
        players.Clear();
        StormChannel.CollectIceObservers(players);
        if(players.Count==0 || total>=60) return;
        bool man=!madeSnowman && total>=3 && random.Next(20)==0;
        int balls=0;
        foreach(var item in items) if(!item.Snowman) balls++;
        if(!man && balls>=9) return;
        Vector3 player=players[random.Next(players.Count)];
        if(WeatherRegions.IsExcluded(LocationChunkHelper.GetBestContaining(player))) return;
        for(int attempt=0;attempt<8;attempt++)
        {
            float angle=(float)random.NextDouble()*Mathf.PI*2, radius=random.Next(5,16);
            var target=player+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
            if(!Ground(target,player.y,out var hit)) continue;
            bool occupied=false;
            foreach(var item in items)
                if((item.Entity.transform.position-hit.point).sqrMagnitude<9f) occupied=true;
            if(occupied) continue;
            int count=man ? 1 : Mathf.Min(3,Mathf.Min(9-balls,60-total));
            for(int i=0;i<count;i++)
            {
                Vector3 pos=hit.point+new Vector3(i==1?.23f:0,0,i==2?.23f:0);
                if(!Ground(pos,player.y,out var floor) || Mathf.Abs(floor.point.y-hit.point.y)>.18f) continue;
                string name=man ? "snowman_network_prefab_"+random.Next(1,4) : "snowball_network_prefab";
                if(Spawn(name,floor.point+Vector3.up*(man?.02f:.14f),man))
                { total++; if(man) madeSnowman=true; }
            }
            return;
        }
    }

    static bool Ground(Vector3 position,float feetY,out RaycastHit hit)
    {
        return Physics.Raycast(new Vector3(position.x,feetY+512,position.z),Vector3.down,out hit,518,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && !hit.rigidbody && hit.normal.y>.9f &&
            Mathf.Abs(hit.point.y-feetY)<2.4f && hit.collider.name!="TownRain solid pond ice" &&
            !hit.collider.GetComponentInParent<Animator>();
    }

    static bool Spawn(string name,Vector3 pos,bool man)
    {
        var chunk=LocationChunkHelper.GetBestContaining(pos);
        if(!chunk || WeatherRegions.IsExcluded(chunk)) return false;
        if(!prefabs.TryGetValue(name,out var prefab))
        {
            prefab=PrefabManager.GetPrefab(name);
            prefabs[name]=prefab;
            if(!prefab) MelonLoader.MelonLogger.Warning("Missing winter prefab "+name);
        }
        if(!prefab) return false;
        SaveMode originalSaveMode=prefab.SaveMode;
        var entity=SpawnHelper.Spawn(prefab,SpawnData.Default,chunk,e=>{
            e.transform.position=pos;
            e.transform.rotation=Quaternion.Euler(0,random.Next(360),0);
            e.Prefab.SaveMode=SaveMode.Ignore;
        });
        if(!entity) return false;
        var row=new Spawned {Entity=entity,Snowman=man};
        if(entity.CommonPickup)
        {
            row.Grabbed=(pickup,hand)=>{ row.Claimed=true; entity.Prefab.SaveMode=originalSaveMode; };
            entity.CommonPickup.PickupGrabbed+=row.Grabbed;
        }
        items.Add(row);
        return true;
    }
}
#endif
