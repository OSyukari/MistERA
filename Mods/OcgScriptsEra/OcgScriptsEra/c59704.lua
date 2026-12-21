local s,id,T=c59704,59704,Era.Tentacle
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,nil,6,2,s.alt,aux.Stringid(id,3),nil,s.altOnce)
	T.effect(c,1,EFFECT_TYPE_QUICK_O,EVENT_FREE_CHAIN,LOCATION_MZONE,s.place,
		function(e,tp) return Duel.IsExistingMatchingCard(s.victim,tp,LOCATION_GRAVE,LOCATION_GRAVE,1,nil) end)
	T.single(c,EFFECT_CANNOT_BE_EFFECT_TARGET,1)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e:SetCode(EFFECT_SEND_REPLACE)
	e:SetRange(LOCATION_MZONE)
	e:SetTarget(s.replace)
	e:SetValue(function(e,tc) return tc==e:GetLabelObject() end)
	e:SetOperation(s.rescue)
	c:RegisterEffect(e)
	T.effect(c,3,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,s.revive,s.ready)
end
function s.alt(tc) return T.monster(tc) and tc:IsType(TYPE_XYZ) end
function s.altOnce(e,tp,chk)
	if chk==0 then return Duel.GetFlagEffect(tp,id)==0 end
	Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1)
end
function s.victim(tc)
	local p=tc:GetOwner()
	return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) and Duel.GetLocationCount(p,LOCATION_SZONE)>0 and tc:IsCanBePlacedOnField(p)
end
function s.place(e,tp)
	local tc=T.select(tp,HINTMSG_TOFIELD,s.victim,LOCATION_GRAVE,LOCATION_GRAVE,1,1,nil):GetFirst()
	if tc and Era.PlaceSeedbed(tc,tp,tc:GetOwner()) then Era.Trigger(e:GetHandler(),"torture_seedbed",tc,50) end
end
function s.defeated(tc,tp)
	local bc=tc:GetReasonCard()
	return tc:IsReason(REASON_BATTLE) and tc:IsControler(1-tp) and tc:IsLocation(LOCATION_MZONE)
		and tc:GetDestination()==LOCATION_GRAVE and bc and bc:IsControler(tp) and T.monster(bc) and s.victim(tc)
end
function s.replace(e,tp,eg,ep,ev,re,r,rp,chk)
	local tc=eg:Filter(s.defeated,nil,tp):GetFirst()
	if chk==0 then return tc and Duel.IsExistingMatchingCard(T.monster,tp,LOCATION_MZONE,0,1,e:GetHandler()) end
	if not tc or not Duel.SelectEffectYesNo(tp,e:GetHandler(),96) then return false end
	e:SetLabelObject(tc)
	return true
end
function s.rescue(e,tp)
	local tc=e:GetLabelObject()
	if tc and Era.PlaceSeedbed(tc,tp,tc:GetOwner()) then Era.Trigger(e:GetHandler(),"rescue",tc,50) end
end
function s.recycle(tc) return T.card(tc) and tc:IsAbleToDeck() end
function s.ready(e,tp)
	return T.palace(tp) and T.canSelf(e,tp) and Duel.IsExistingMatchingCard(s.recycle,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,3,e:GetHandler())
end
function s.revive(e,tp)
	local g=T.select(tp,HINTMSG_TODECK,s.recycle,LOCATION_GRAVE+LOCATION_REMOVED,0,3,3,e:GetHandler())
	if #g==3 and Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==3 then T.self(e,tp) end
end
