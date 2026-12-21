local s,id,T=c39705,39705,Era.Tentacle
function s.initial_effect(c)
	T.deploy(c,function(tp) return Duel.IsExistingMatchingCard(Era.IsSeedbed,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end)
	T.effect(c,2,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F,EVENT_BATTLED,nil,s.take,nil,s.canTake)
	T.single(c,EFFECT_INDESTRUCTABLE_BATTLE,1)
end
function s.canTake(e,tp)
	local tc=e:GetHandler():GetBattleTarget()
	return tc and tc:IsControler(1-tp) and tc:IsFaceup() and Era.IsFemale(tc)
		and tc:IsControlerCanBeChanged() and not tc:IsStatus(STATUS_BATTLE_DESTROYED)
end
function s.take(e,tp)
	local c=e:GetHandler()
	local tc=c:GetBattleTarget()
	if tc and tc:IsRelateToBattle() and Duel.GetControl(tc,tp) then
		Era.MarkSeedbed(tc)
		Era.Trigger(c,"hypno_oral",tc)
	end
end
