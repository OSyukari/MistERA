-- Inspiring Gladiolus
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,s.mill,s.canMill))
	local e=tr.effect(c,2,tr.watch,EVENT_SPSUMMON_SUCCESS,LOCATION_GRAVE,s.attach,nil,s.xyz,nil,EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_DELAY,id)
	e:SetTarget(s.target)
	c:RegisterEffect(e)
end
function s.filter(c) return c:IsSetCard(Era.SET_TRINITY) and c:IsType(TYPE_MONSTER) and c:IsAbleToGrave() end
function s.canMill(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
function s.mill(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil):GetFirst()
	if tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_GRAVE) then
		Duel.Recover(tp,math.max(0,tc:GetTextAttack(),tc:GetTextDefense()),REASON_EFFECT)
	end
end
function s.rank(c,tp) return c:IsFaceup() and c:IsControler(tp) and c:IsType(TYPE_XYZ) and c:IsRank(3) end
function s.xyz(e,tp,eg) return eg:IsExists(s.rank,1,nil,tp) end
function s.material(c) return c:IsType(TYPE_MONSTER) and Era.BACost(c)==3 end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and s.rank(chkc,tp) end
	if chk==0 then return Duel.IsExistingTarget(s.rank,tp,LOCATION_MZONE,0,1,nil,tp)
		and Duel.IsExistingMatchingCard(s.material,tp,LOCATION_GRAVE,0,2,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	Duel.SelectTarget(tp,s.rank,tp,LOCATION_MZONE,0,1,1,nil,tp)
end
function s.attach(e,tp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() or tc:IsImmuneToEffect(e)
		or not e:GetHandler():IsRelateToEffect(e) or not Duel.IsExistingMatchingCard(s.material,tp,LOCATION_GRAVE,0,2,nil) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local g=Duel.SelectMatchingCard(tp,s.material,tp,LOCATION_GRAVE,0,2,2,nil)
	g:AddCard(e:GetHandler())
	Duel.Overlay(tc,g)
end
