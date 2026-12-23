local s,id,T=c59701,59701,Era.Tentacle
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,nil,4,2,function(tc) return T.monster(tc) and tc:IsLevel(1) end,aux.Stringid(id,0))
	T.effect(c,1,T.trigger,EVENT_BATTLE_START,nil,s.weaken,nil,function(e) return e:GetHandler():GetBattleTarget()~=nil end,s.cost,0,false)
	T.effect(c,2,T.trigger,EVENT_BATTLE_DESTROYING,nil,s.equip,nil,s.canEquip,nil,0)
	T.effect(c,3,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,s.attach,nil,nil,s.pay)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EFFECT_DESTROY_REPLACE)
	e:SetTarget(s.replace)
	e:SetOperation(function(e,tp) e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_EFFECT+REASON_REPLACE) end)
	c:RegisterEffect(e)
	-- JP 59701 L416-470: End Phase recurring swarm torment on all Seedbed Monster Cards in both S&T zones.
	local ep=Effect.CreateEffect(c)
	ep:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	ep:SetCode(EVENT_PHASE+PHASE_END)
	ep:SetRange(LOCATION_MZONE)
	ep:SetCountLimit(1)
	ep:SetOperation(s.endPhase)
	c:RegisterEffect(ep)
end
function s.tier(c)
	local n=c:GetOverlayCount()
	if n>=20 then return 4 elseif n>=15 then return 3 elseif n>=10 then return 2 elseif n>=5 then return 1 else return 0 end
end
function s.szSeedbed(tc) return Era.IsSeedbed(tc) and tc:GetOriginalType()&TYPE_MONSTER~=0 end
function s.endPhase(e,tp)
	local c=e:GetHandler()
	local tier=s.tier(c)
	for _,side in ipairs({{LOCATION_SZONE,0},{0,LOCATION_SZONE}}) do
		local g=Duel.GetMatchingGroup(s.szSeedbed,tp,side[1],side[2],nil)
		for tc in aux.Next(g) do
			Era.Trigger(c,"swarm_endPhase",tc,tier)
		end
	end
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:CheckRemoveOverlayCard(tp,1,REASON_COST) end
	local count=c:GetOverlayCount()
	c:RemoveOverlayCard(tp,1,count,REASON_COST)
	e:SetLabel(count-c:GetOverlayCount())
end
function s.weaken(e,tp)
	local c=e:GetHandler()
	local tc=c:GetBattleTarget()
	if not tc or not tc:IsRelateToBattle() then return end
	T.apply(c,tc,EFFECT_UPDATE_ATTACK,-200*e:GetLabel())
	T.apply(c,tc,EFFECT_UPDATE_DEFENSE,-200*e:GetLabel())
end
function s.canEquip(e,tp)
	local tc=e:GetHandler():GetBattleTarget()
	return tc and Era.IsFemale(tc) and tc:IsLocation(LOCATION_GRAVE) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
end
function s.equip(e,tp)
	local c=e:GetHandler()
	local tc=c:GetBattleTarget()
	if tc and tc:IsLocation(LOCATION_GRAVE) and c:IsRelateToEffect(e) and T.equip(c,tp,tc,c) then
		Era.MarkSeedbed(tc)
		Era.Trigger(c,"swarm_bind",tc,s.tier(c))
	end
end
function s.mat(tc) return Era.IsSeedbed(tc) and tc:GetOriginalType()&TYPE_MONSTER~=0 and tc:IsAbleToGraveAsCost() end
function s.pay(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.mat,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
	local tc=T.select(tp,HINTMSG_TOGRAVE,s.mat,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil):GetFirst()
	if Duel.SendtoGrave(tc,REASON_COST)>0 then Era.Trigger(e:GetHandler(),"swarm_consume",tc,e:GetHandler():GetOverlayCount()) end
end
function s.attach(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local n=Duel.GetMatchingGroupCount(T.card,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,nil)
	Era.AddXyzMaterial(c,tp,T.either(tp) and n*2 or n)
end
function s.replace(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return not c:IsReason(REASON_REPLACE) and c:CheckRemoveOverlayCard(tp,1,REASON_EFFECT) end
	return Duel.SelectEffectYesNo(tp,c,96)
end
