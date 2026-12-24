-- ロックワンド・オーク (internal name, despite the スロウロック filename)
local s,id=GetID()
local O=Era.Orc
function s.initial_effect(c)
	O.mainDeck(c,id)
	Duel.AddCustomActivityCounter(id,ACTIVITY_CHAIN,s.exclude)
	local search=Effect.CreateEffect(c)
	search:SetDescription(aux.Stringid(id,1))
	search:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND+CATEGORY_DESTROY)
	search:SetType(EFFECT_TYPE_IGNITION)
	search:SetRange(LOCATION_MZONE)
	search:SetCountLimit(1,id)
	search:SetCondition(s.condition)
	search:SetTarget(s.target)
	search:SetOperation(s.search)
	c:RegisterEffect(search)
end
function s.exclude(re)
	local c=re:GetHandler()
	return not (re:IsActiveType(TYPE_MONSTER) and c:IsSetCard(SET_ORC) and not c:IsCode(id))
end
function s.condition(e,tp)
	return Era.Orc.opponentFemale(tp) or Duel.GetCustomActivityCount(id,tp,ACTIVITY_CHAIN)>0
		or Duel.GetCustomActivityCount(id,1-tp,ACTIVITY_CHAIN)>0
end
function s.spell(c)
	return c:IsSetCard(SET_ORC) and c:IsType(TYPE_SPELL) and c:IsAbleToHand()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.spell,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,e:GetHandler(),1,0,0)
end
function s.search(e,tp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.spell,tp,LOCATION_DECK,0,1,1,nil)
	if #g==0 or Duel.SendtoHand(g,nil,REASON_EFFECT)==0 then return end
	Duel.ConfirmCards(1-tp,g)
	Duel.BreakEffect()
	if c:IsRelateToEffect(e) then Duel.Destroy(c,REASON_EFFECT) end
end
