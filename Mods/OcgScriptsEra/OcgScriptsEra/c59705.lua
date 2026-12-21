local s,id,T=c59705,59705,Era.Tentacle
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,3,function(g) return g:GetClassCount(Card.GetCode)==#g and g:IsExists(T.monster,1,nil) end)
	T.single(c,EFFECT_CANNOT_BE_BATTLE_TARGET,1,s.guard)
	T.single(c,EFFECT_CANNOT_BE_EFFECT_TARGET,aux.tgoval,s.guard)
	T.effect(c,1,T.forced,EVENT_BATTLED,LOCATION_MZONE,s.spawn,nil,s.battle,nil,0,false)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetRange(LOCATION_MZONE)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e:SetCountLimit(1,id)
	e:SetCategory(CATEGORY_DESTROY+CATEGORY_TODECK)
	e:SetTarget(s.target)
	e:SetOperation(s.destroy)
	c:RegisterEffect(e)
end
function s.guard(e) return Duel.IsExistingMatchingCard(T.monster,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,e:GetHandler()) end
function s.battle(e,tp)
	local a,b=Duel.GetAttacker(),Duel.GetAttackTarget()
	return T.palace(tp) and a and b and (a:IsControler(tp) and T.monster(a) or b:IsControler(tp) and T.monster(b))
end
function s.spawn(e,tp)
	Duel.SendtoGrave(Duel.CreateToken(tp,199700),REASON_EFFECT)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local opp=Duel.IsExistingMatchingCard(T.card,tp,LOCATION_GRAVE,0,5,nil) and LOCATION_ONFIELD or 0
	if chkc then return chkc:IsOnField() and (chkc:IsControler(tp) or opp~=0) and chkc:IsDestructable() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsDestructable,tp,LOCATION_ONFIELD,opp,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectTarget(tp,Card.IsDestructable,tp,LOCATION_ONFIELD,opp,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
end
function s.destroy(e,tp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or Duel.Destroy(tc,REASON_EFFECT)==0 then return end
	local n=Duel.GetMatchingGroupCount(T.card,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,nil)
	if n<1 then return end
	local g=T.select(tp,HINTMSG_TODECK,Card.IsAbleToDeck,LOCATION_REMOVED,0,0,n,nil)
	if #g>0 then Duel.SendtoDeck(g,nil,SEQ_DECKBOTTOM,REASON_EFFECT) end
end
