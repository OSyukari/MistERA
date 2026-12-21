-- Anusphere - Evil Tail
local s,id=c39552,39552
function s.initial_effect(c)
	local T=Era.Anusphere
	T.union(c,id,s.release)
	T.equipEffect(c,EFFECT_SET_ATTACK_FINAL,0)
	T.equipEffect(c,EFFECT_INDESTRUCTABLE_EFFECT,1,s.protected)
end
function s.protected(e)
	local tc=e:GetHandler():GetEquipTarget()
	return tc and (tc:IsSetCard(SET_GUSTO)
		or Era.Get("sensitivity_a",Era.OriginOwner(tc),Era.OriginCode(tc))>=3)
end
function s.recover(tc) return tc:IsSetCard(SET_ANUSPHERE) and tc:IsAbleToHand() end
function s.release(c,tp,tc)
	Duel.Destroy(tc,REASON_EFFECT)
	if Duel.IsExistingMatchingCard(s.recover,tp,LOCATION_GRAVE,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Era.MC.search(tp,LOCATION_GRAVE,s.recover,false)
	end
end
