local s,id,T=c59702,59702,Era.Tentacle
function s.initial_effect(c)
	c:EnableReviveLimit()
	T.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_EXTRA,s.deploy,s.ready,nil,nil,nil,id+EFFECT_COUNT_CODE_DUEL)
	T.effect(c,2,T.trigger,EVENT_SPSUMMON_SUCCESS,nil,s.feed,
		function(e,tp) return Duel.IsExistingMatchingCard(s.banish,tp,LOCATION_HAND+LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil) end)
	T.effect(c,3,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,s.revive,s.canRevive,nil,s.cost)
	T.effect(c,4,T.watch,EVENT_PHASE+PHASE_STANDBY,LOCATION_MZONE,s.mark,nil,s.turn)
	for _,code in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT,EFFECT_SET_POSITION}) do
		T.aura(c,code,LOCATION_MZONE,0,LOCATION_MZONE,function(e,tc) return Era.IsSeedbed(tc) end,code==EFFECT_SET_POSITION and POS_FACEUP_DEFENSE or nil)
	end
end
function s.family(tc) return T.card(tc) or Era.IsSeedbed(tc) end
function s.ready(e,tp)
	local c=e:GetHandler()
	local zone=LOCATION_ONFIELD+LOCATION_GRAVE
	return Duel.IsExistingMatchingCard(s.family,tp,zone,zone,10,nil) and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false)
end
function s.deploy(e,tp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0 and Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)>0 then c:CompleteProcedure() end
end
function s.banish(tc) return s.family(tc) and tc:IsAbleToRemove() end
function s.feed(e,tp)
	local c=e:GetHandler()
	local g=T.select(tp,HINTMSG_REMOVE,s.banish,LOCATION_HAND+LOCATION_ONFIELD+LOCATION_GRAVE,0,1,99,nil)
	if #g==0 then return end
	local n=Duel.Remove(g,POS_FACEUP,REASON_EFFECT)
	if c:IsRelateToEffect(e) then Era.AddXyzMaterial(c,tp,n) end
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:CheckRemoveOverlayCard(tp,1,REASON_COST) end
	c:RemoveOverlayCard(tp,1,1,REASON_COST)
end
function s.monster(tc,e,tp) return tc:IsFaceup() and tc:IsCanBeSpecialSummoned(e,0,tp,false,false) end
function s.canRevive(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.monster,tp,LOCATION_REMOVED,0,1,nil,e,tp)
end
function s.revive(e,tp)
	if not s.canRevive(e,tp) then return end
	local tc=T.select(tp,HINTMSG_SPSUMMON,s.monster,LOCATION_REMOVED,0,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP) then
		T.apply(e:GetHandler(),tc,EFFECT_ADD_SETCODE,SET_TENTACLE)
		Duel.SpecialSummonComplete()
	end
end
function s.victim(tc) return tc:IsFaceup() and Era.IsGendered(tc) end
function s.turn(e,tp) return Duel.GetTurnPlayer()==tp and Duel.IsExistingMatchingCard(s.victim,tp,0,LOCATION_MZONE,1,nil) end
function s.mark(e,tp)
	local g=Duel.GetMatchingGroup(s.victim,tp,0,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		if not tc:IsImmuneToEffect(e) then
			if not Era.IsSeedbed(tc) then Era.MarkSeedbed(tc)
			elseif Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 then Duel.SendtoGrave(tc,REASON_EFFECT)
			else Era.PlaceSeedbed(tc,tp,1-tp) end
		end
	end
end
