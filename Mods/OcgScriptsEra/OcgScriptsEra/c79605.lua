--79605 産卵 (Oviposition)
local s,id=GetID()
local EGG_RACES=RACE_DRAGON+RACE_WINDBEAST+RACE_REPTILE+RACE_DINOSAUR+RACE_INSECT+RACE_FISH+RACE_SEASERPENT+RACE_AQUA
function s.initial_effect(c)
	--① Target 1 Lv2+ female Dragon/Winged Beast/Reptile/Dinosaur/Insect/Fish/Sea Serpent/Aqua monster on field -> add 1 monster from Deck with same Type and lower Level
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.thfilter(c,race,lv)
	return c:IsType(TYPE_MONSTER) and c:IsRace(race) and c:GetLevel()>0 and c:GetLevel()<lv and c:IsAbleToHand()
end
function s.tgfilter(c,tp)
	return c:IsFaceup() and Era.IsFemale(c) and c:IsRace(EGG_RACES) and c:IsLevelAbove(2)
		and Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil,c:GetRace(),c:GetLevel())
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and s.tgfilter(chkc,tp) end
	if chk==0 then return Duel.IsExistingTarget(s.tgfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	Duel.SelectTarget(tp,s.tgfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,tp)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if not (tc and tc:IsRelateToEffect(e) and tc:IsFaceup()) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil,tc:GetRace(),tc:GetLevel())
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,g)
		Era.Trigger(e:GetHandler(),"oviposition",tc,g:GetFirst():GetLevel(),e:GetHandler())
	end
end
