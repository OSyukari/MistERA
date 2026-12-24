-- オークの謝肉祭
local s,id=GetID()
local O=Era.Orc
function s.initial_effect(c)
	local search=Effect.CreateEffect(c)
	search:SetDescription(aux.Stringid(id,0))
	search:SetType(EFFECT_TYPE_ACTIVATE)
	search:SetCode(EVENT_FREE_CHAIN)
	search:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND+CATEGORY_DESTROY)
	search:SetCountLimit(1,id)
	search:SetTarget(s.searchTarget)
	search:SetOperation(s.search)
	c:RegisterEffect(search)
	-- Approved printed ②: opponent's turn on destruction, despite the WIP
	-- CARDCAN checking for the activating player's Main Phase.
	local summon=Effect.CreateEffect(c)
	summon:SetDescription(aux.Stringid(id,1))
	summon:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	summon:SetProperty(EFFECT_FLAG_DELAY+EFFECT_FLAG_DAMAGE_STEP)
	summon:SetRange(LOCATION_GRAVE)
	summon:SetCode(EVENT_DESTROYED)
	summon:SetCategory(CATEGORY_SUMMON)
	summon:SetCountLimit(1,id+100000)
	summon:SetCondition(s.condition)
	summon:SetCost(aux.bfgcost)
	summon:SetLabelObject(O.summonProcedure(c))
	summon:SetTarget(s.summonTarget)
	summon:SetOperation(s.summon)
	c:RegisterEffect(summon)
end
function s.searchTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(aux.TRUE,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil)
		and Duel.IsExistingMatchingCard(O.searchable,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.destroyable(tc,atk)
	return tc:IsFaceup() and tc:GetAttack()<=atk
end
function s.search(e,tp)
	local max=Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) and 2 or 1
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,O.searchable,tp,LOCATION_DECK,0,1,max,nil)
	if #g==0 or Duel.SendtoHand(g,nil,REASON_EFFECT)==0 then return end
	local added=g:Filter(Card.IsLocation,nil,LOCATION_HAND)
	if #added==0 then return end
	Duel.ConfirmCards(1-tp,added)
	local atk=added:GetSum(Card.GetTextAttack)
	if not Duel.IsExistingMatchingCard(s.destroyable,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,atk)
		or not Duel.SelectYesNo(tp,aux.Stringid(id,0)) then return end
	Duel.BreakEffect()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local target=Duel.SelectMatchingCard(tp,s.destroyable,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,atk)
	if #target>0 then Duel.Destroy(target,REASON_EFFECT) end
end
function s.destroyed(tc,tp)
	return tc:IsPreviousControler(tp) and tc:IsPreviousLocation(LOCATION_MZONE)
		and tc:IsPreviousSetCard(SET_ORC)
end
function s.condition(e,tp,eg)
	return Duel.GetTurnPlayer()~=tp and eg:IsExists(s.destroyed,1,nil,tp)
end
function s.summonTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(O.summonable,tp,LOCATION_HAND,0,1,nil,e:GetLabelObject()) end
	Duel.SetOperationInfo(0,CATEGORY_SUMMON,nil,1,tp,LOCATION_HAND)
end
function s.summon(e,tp)
	O.summon(e,tp,O.summonable)
end
