-- Ɽꓤuin Magician
local s,id=GetID()
local R=Era.Rogue
function s.initial_effect(c)
	R.starter(c,true)
	R.materialTrigger(c,s.target,s.recover,s.cost)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return R.canRestrict(tp) end
	R.restrict(e:GetHandler(),tp)
end
function s.filter(c) return R.rogue(c) and c:IsAbleToHand() end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_GRAVE)
end
function s.recover(e,tp)
	R.take(tp,Duel.GetMatchingGroup(s.filter,tp,LOCATION_GRAVE,0,nil))
end
