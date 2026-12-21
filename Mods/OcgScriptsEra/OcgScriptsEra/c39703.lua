local s,id,T=c39703,39703,Era.Tentacle
function s.initial_effect(c)
	T.deploy(c,T.either,s.cost)
	T.single(c,EFFECT_UPDATE_ATTACK,2000,s.battle)
	T.effect(c,2,T.trigger,EVENT_BATTLE_DESTROYING,nil,s.capture,nil,s.canCapture,nil,0,false)
	T.effect(c,3,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,s.destroy,
		function(e,tp) return Duel.IsExistingMatchingCard(Card.IsDestructable,tp,0,LOCATION_MZONE,1,nil) end)
end
function s.filter(c) return T.card(c) and not c:IsCode(id) and c:IsAbleToRemoveAsCost() end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.Remove(T.select(tp,HINTMSG_REMOVE,s.filter,LOCATION_GRAVE,0,1,1,nil),POS_FACEUP,REASON_COST)
end
function s.battle(e)
	local c=e:GetHandler()
	local tc=c:GetBattleTarget()
	local phase=Duel.GetCurrentPhase()
	return Duel.GetAttacker()==c and tc and Era.IsFemale(tc) and (phase==PHASE_DAMAGE or phase==PHASE_DAMAGE_CAL)
end
function s.canCapture(e,tp)
	local tc=e:GetHandler():GetBattleTarget()
	return tc and Duel.GetAttacker()==e:GetHandler() and tc:IsLocation(LOCATION_GRAVE) and Era.IsFemale(tc)
		and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
end
function s.capture(e,tp)
	local c=e:GetHandler()
	local tc=c:GetBattleTarget()
	if tc and tc:IsLocation(LOCATION_GRAVE) and Era.PlaceSeedbed(tc,tp) then Era.Trigger(c,"capture_stork",tc,300) end
end
function s.destroy(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local g=T.select(tp,HINTMSG_DESTROY,Card.IsDestructable,0,LOCATION_MZONE,1,1,nil)
	local tc=g:GetFirst()
	if not tc then return end
	g:AddCard(c)
	if Duel.Destroy(g,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_GRAVE) and Era.IsFemale(tc)
		and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.SelectYesNo(tp,aux.Stringid(id,1))
		and Era.PlaceSeedbed(tc,tp) then Era.Trigger(c,"capture_stork",tc,100) end
end
